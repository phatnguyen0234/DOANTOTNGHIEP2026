using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Menu Unity Editor để bật/tắt nhanh chế độ Backdoor Exit và chạy kiểm định vị trí đặt cầu thang test
// trên toàn bộ Map Layout mà không cần chỉnh sửa trực tiếp Scene Mine.unity.
public static class MineBackdoorTestMenu
{
    private const string ToggleMenuPath = "Tools/Mining/Test/Enable Backdoor Exit";
    private const string VerifyMenuPath = "Tools/Mining/Test/Verify Backdoor Exit Placement";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";
    private const string MapsFolderPath = "Assets/Data/Mining/Maps";
    private const float MaxExpectedInteractDistance = 2.5f;

    [MenuItem(ToggleMenuPath, priority = 10)]
    public static void ToggleBackdoorExit()
    {
        bool nextState = !MineBackdoorExitTester.IsEnabled;
        MineBackdoorExitTester.SetEnabled(nextState, showToast: Application.isPlaying);
        Menu.SetChecked(ToggleMenuPath, nextState);
    }

    [MenuItem(ToggleMenuPath, validate = true)]
    private static bool ValidateToggleBackdoorExit()
    {
        Menu.SetChecked(ToggleMenuPath, MineBackdoorExitTester.IsEnabled);
        return true;
    }

    [MenuItem(VerifyMenuPath, priority = 20)]
    public static void VerifyBackdoorExitPlacement()
    {
        int passed = 0;
        int failed = 0;
        StringBuilder report = new StringBuilder();
        report.AppendLine("=== MINE BACKDOOR EXIT PLACEMENT VERIFICATION ===");

        // 1. Kiểm định trên tất cả MineMapData layout trong Assets/Data/Mining/Maps
        string[] mapGuids = AssetDatabase.FindAssets("t:MineMapData", new[] { MapsFolderPath });
        if (mapGuids.Length == 0)
        {
            failed++;
            report.AppendLine($"[FAIL] Không tìm thấy MineMapData nào trong '{MapsFolderPath}'.");
        }
        else
        {
            MineFloorData dummyFloor = ScriptableObject.CreateInstance<MineFloorData>();
            try
            {
                for (int i = 0; i < mapGuids.Length; i++)
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(mapGuids[i]);
                    MineMapData mapData = AssetDatabase.LoadAssetAtPath<MineMapData>(assetPath);
                    if (mapData == null) continue;

                    VerifySingleLayout(mapData, dummyFloor, ref passed, ref failed, report);
                }
            }
            finally
            {
                Object.DestroyImmediate(dummyFloor);
            }
        }

        // 2. Kiểm định dữ liệu tầng mẫu trong MineFloorDatabase (bao gồm tầng 1, 5, 41, 81 và tầng cuối 120)
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            failed++;
            report.AppendLine($"[FAIL] Không tìm thấy MineFloorDatabase tại '{FloorDatabasePath}'.");
        }
        else
        {
            int maxFloor = db.MaxFloorNumber;
            if (maxFloor > 0 && !db.HasFloor(maxFloor + 1))
            {
                passed++;
                report.AppendLine($"[PASS] Tầng cuối (Tầng {maxFloor}): HasFloor({maxFloor + 1}) == false → không mở Backdoor Exit.");
            }
            else
            {
                failed++;
                report.AppendLine($"[FAIL] Kiểm tra tầng cuối thất bại (MaxFloorNumber = {maxFloor}).");
            }

            int[] sampleFloors = { 1, 5, 41, 81 };
            for (int i = 0; i < sampleFloors.Length; i++)
            {
                int floorNum = sampleFloors[i];
                MineFloorData floor = db.GetFloorData(floorNum);
                if (floor == null || floor.MapData == null)
                {
                    failed++;
                    report.AppendLine($"[FAIL] Tầng mẫu {floorNum} thiếu MineFloorData hoặc MapData.");
                    continue;
                }

                bool hasNext = db.HasFloor(floorNum + 1);
                if (!hasNext)
                {
                    failed++;
                    report.AppendLine($"[FAIL] Tầng mẫu {floorNum} không có tầng kế tiếp ({floorNum + 1}).");
                    continue;
                }

                VerifySingleLayout(floor.MapData, floor, ref passed, ref failed, report, labelPrefix: $"Floor {floorNum} ({floor.Zone})");
            }
        }

        report.AppendLine($"=== RESULT: {passed} PASSED | {failed} FAILED ===");

        if (failed == 0)
        {
            Debug.Log(report.ToString());
        }
        else
        {
            Debug.LogError(report.ToString());
        }
    }

    private static void VerifySingleLayout(
        MineMapData mapData,
        MineFloorData floorData,
        ref int passed,
        ref int failed,
        StringBuilder report,
        string labelPrefix = null)
    {
        string label = string.IsNullOrEmpty(labelPrefix)
            ? $"Layout '{mapData.MapId}'"
            : $"{labelPrefix} / '{mapData.MapId}'";

        if (mapData.MapPrefab == null)
        {
            failed++;
            report.AppendLine($"[FAIL] {label}: MapPrefab bị null.");
            return;
        }

        MineMapInstance instance = Object.Instantiate(mapData.MapPrefab);
        try
        {
            instance.CollectSpawnPoints();

            MineSpawnPlan plan = BuildMinimalPlanForValidation(instance);
            MineMapValidationResult validation = MineMapValidator.Validate(instance, mapData, floorData, plan);

            MineGeneratedMapResult fakeResult = new MineGeneratedMapResult
            {
                Success = true,
                MapInstance = instance,
                EntryWorldPosition = instance.GetCellCenterWorld(plan.EntryCell),
                AppliedPlan = plan,
                ValidationResult = validation
            };

            bool resolved = MineBackdoorExitTester.TryResolveBackdoorCell(instance, fakeResult, exitController: null, out Vector3Int backdoorCell);
            if (!resolved)
            {
                failed++;
                report.AppendLine($"[FAIL] {label}: TryResolveBackdoorCell không tìm được ô hợp lệ quanh Entry {plan.EntryCell}.");
                return;
            }

            List<string> issues = new List<string>();
            if (!instance.IsStructurallyWalkable(backdoorCell))
            {
                issues.Add($"ô {backdoorCell} không walkable");
            }
            if (backdoorCell == plan.EntryCell)
            {
                issues.Add("trùng EntryCell");
            }
            if (plan.ReturnDoorCell.HasValue && backdoorCell == plan.ReturnDoorCell.Value)
            {
                issues.Add("trùng ReturnDoorCell");
            }
            if (validation.ReachableCells.Count > 0 && !validation.ReachableCells.Contains(backdoorCell))
            {
                issues.Add($"ô {backdoorCell} không nằm trong ReachableCells");
            }

            Vector3 entryWorld = instance.GetCellCenterWorld(plan.EntryCell);
            Vector3 backdoorWorld = instance.GetCellCenterWorld(backdoorCell);
            float dist = Vector2.Distance(entryWorld, backdoorWorld);
            if (dist > MaxExpectedInteractDistance)
            {
                issues.Add($"khoảng cách từ Entry quá xa ({dist:0.00} > {MaxExpectedInteractDistance:0.00})");
            }

            if (issues.Count > 0)
            {
                failed++;
                report.AppendLine($"[FAIL] {label}: {string.Join(", ", issues)}.");
            }
            else
            {
                passed++;
                report.AppendLine($"[PASS] {label}: Entry={plan.EntryCell} → Backdoor={backdoorCell} (dist={dist:0.00}).");
            }
        }
        finally
        {
            Object.DestroyImmediate(instance.gameObject);
        }
    }

    private static MineSpawnPlan BuildMinimalPlanForValidation(MineMapInstance map)
    {
        MineSpawnPlan plan = new MineSpawnPlan
        {
            EntryCell = map.EntryPoint != null ? map.WorldToCell(map.EntryPoint.transform.position) : Vector3Int.zero
        };

        if (map.ReturnDoor != null)
        {
            plan.ReturnDoorCell = map.WorldToCell(map.ReturnDoor.transform.position);
        }

        for (int i = 0; i < map.ExitPoints.Count; i++)
        {
            Vector3Int cell = map.WorldToCell(map.ExitPoints[i].transform.position);
            if (map.IsStructurallyWalkable(cell) && !plan.CandidateExitCells.Contains(cell))
            {
                plan.CandidateExitCells.Add(cell);
            }
        }

        return plan;
    }
}
