using System.Collections.Generic;
using UnityEngine;

// Kế hoạch vị trí spawn đã snap theo tọa độ ô Grid trước khi Instantiate thực thể.
public class MineSpawnPlan
{
    public Vector3Int EntryCell;
    public Vector3Int? ReturnDoorCell;
    public readonly List<Vector3Int> CandidateExitCells = new List<Vector3Int>();
    public readonly List<Vector3Int> PlannedRockCells = new List<Vector3Int>();
    public readonly List<Vector3Int> PlannedOreCells = new List<Vector3Int>();
    public readonly List<Vector3Int> PlannedEnemyCells = new List<Vector3Int>();
    public Vector3Int? PlannedRewardChestCell;
}

// Kết quả kiểm định hợp lệ của một bản đồ hầm mỏ.
public class MineMapValidationResult
{
    public bool IsValid;
    public readonly List<string> Errors = new List<string>();
    public readonly List<string> Warnings = new List<string>();
    public readonly HashSet<Vector3Int> ReachableCells = new HashSet<Vector3Int>();
    public readonly List<Vector3Int> ValidExitCells = new List<Vector3Int>();
}

// Dịch vụ thuần C# kiểm tra tính hợp lệ của bản đồ hầm mỏ bằng BFS trên lưới Tilemap.
public static class MineMapValidator
{
    private static readonly Vector3Int[] CardinalDirections =
    {
        Vector3Int.up,
        Vector3Int.down,
        Vector3Int.left,
        Vector3Int.right
    };

    public static MineMapValidationResult Validate(
        MineMapInstance map,
        MineMapData mapData,
        MineFloorData floorData,
        MineSpawnPlan plan)
    {
        MineMapValidationResult result = new MineMapValidationResult();

        if (map == null || mapData == null || floorData == null || plan == null)
        {
            result.Errors.Add("Thiếu dữ liệu đầu vào (map / mapData / floorData / plan null).");
            result.IsValid = false;
            return result;
        }

        // Quy tắc 1: Tilemap mặt sàn phải tồn tại
        if (map.FloorTilemap == null)
        {
            result.Errors.Add($"Map '{mapData.MapId}' chưa được gán FloorTilemap.");
            result.IsValid = false;
            return result;
        }

        // Quy tắc 2: Entry hợp lệ (đúng 1 điểm và nằm trên ô đi được)
        if (map.EntryPointCount != 1 || map.EntryPoint == null)
        {
            result.Errors.Add($"Map '{mapData.MapId}' phải có đúng 1 EntryPoint (hiện có: {map.EntryPointCount}).");
        }
        else if (!map.IsStructurallyWalkable(plan.EntryCell))
        {
            result.Errors.Add($"EntryCell {plan.EntryCell} của map '{mapData.MapId}' không nằm trên FloorTilemap hoặc bị WallTilemap chắn.");
        }

        // Quy tắc 3 & 4 & 5: Kiểm tra trùng lặp, chặn Entry và SafeZone
        HashSet<Vector3Int> occupied = new HashSet<Vector3Int>();
        occupied.Add(plan.EntryCell);

        if (plan.ReturnDoorCell.HasValue && map.IsStructurallyWalkable(plan.ReturnDoorCell.Value))
        {
            if (!occupied.Add(plan.ReturnDoorCell.Value))
            {
                result.Warnings.Add($"ReturnDoorCell {plan.ReturnDoorCell.Value} trùng với EntryCell.");
            }
        }

        HashSet<Vector3Int> blockingCells = new HashSet<Vector3Int>();
        ValidateCellGroup(map, plan.PlannedRockCells, "Rock", occupied, blockingCells, result);
        ValidateCellGroup(map, plan.PlannedOreCells, "Ore", occupied, blockingCells, result);

        // Kiểm tra Entry không bị chặn kín cả 4 hướng xung quanh
        int openAdjacentCount = 0;
        for (int i = 0; i < CardinalDirections.Length; i++)
        {
            Vector3Int neighbor = plan.EntryCell + CardinalDirections[i];
            if (map.IsStructurallyWalkable(neighbor) && !blockingCells.Contains(neighbor))
            {
                openAdjacentCount++;
            }
        }

        if (openAdjacentCount == 0)
        {
            result.Errors.Add($"EntryCell {plan.EntryCell} bị chặn kín cả 4 hướng (tường hoặc đá/quặng).");
        }

        // Kiểm tra Enemy không trùng ô và không nằm trong SafeZone quanh Entry
        Vector3 entryWorld = map.GetCellCenterWorld(plan.EntryCell);
        float safeRadius = mapData.SafeZoneRadius;

        for (int i = 0; i < plan.PlannedEnemyCells.Count; i++)
        {
            Vector3Int enemyCell = plan.PlannedEnemyCells[i];
            if (!map.IsStructurallyWalkable(enemyCell))
            {
                result.Errors.Add($"EnemyCell {enemyCell} nằm ngoài vùng đi được.");
                continue;
            }

            if (!occupied.Add(enemyCell))
            {
                result.Errors.Add($"EnemyCell {enemyCell} bị trùng vị trí với đối tượng khác.");
            }

            Vector3 enemyWorld = map.GetCellCenterWorld(enemyCell);
            if (Vector2.Distance(entryWorld, enemyWorld) <= safeRadius)
            {
                result.Errors.Add($"EnemyCell {enemyCell} nằm trong SafeZone (bán kính {safeRadius:0.0}) quanh Entry.");
            }
        }

        if (plan.PlannedRewardChestCell.HasValue)
        {
            Vector3Int chestCell = plan.PlannedRewardChestCell.Value;
            if (!map.IsStructurallyWalkable(chestCell))
            {
                result.Errors.Add($"RewardChestCell {chestCell} không nằm trên ô đi được.");
            }
            else if (!occupied.Add(chestCell))
            {
                result.Errors.Add($"RewardChestCell {chestCell} bị trùng vị trí với đối tượng khác.");
            }
        }

        // Quy tắc 6: Đủ SpawnPoint theo yêu cầu tầng
        if (floorData.RockCountRange.x > 0 && map.RockPoints.Count < floorData.RockCountRange.x)
        {
            result.Warnings.Add($"Tầng {floorData.FloorNumber} yêu cầu tối thiểu {floorData.RockCountRange.x} Rock nhưng Map chỉ có {map.RockPoints.Count} RockPoints.");
        }

        if (floorData.OreCountRange.x > 0 && map.OrePoints.Count < floorData.OreCountRange.x)
        {
            result.Warnings.Add($"Tầng {floorData.FloorNumber} yêu cầu tối thiểu {floorData.OreCountRange.x} Ore nhưng Map chỉ có {map.OrePoints.Count} OrePoints.");
        }

        if (floorData.EnemyCountRange.x > 0 && map.EnemyPoints.Count < floorData.EnemyCountRange.x)
        {
            result.Warnings.Add($"Tầng {floorData.FloorNumber} yêu cầu tối thiểu {floorData.EnemyCountRange.x} Enemy nhưng Map chỉ có {map.EnemyPoints.Count} EnemyPoints.");
        }

        if (floorData.HasRewardChest && !plan.PlannedRewardChestCell.HasValue)
        {
            result.Errors.Add($"Tầng {floorData.FloorNumber} bật HasRewardChest nhưng Map '{mapData.MapId}' không có RewardChest SpawnPoint hợp lệ.");
        }

        // Quy tắc 7: Connectivity (BFS 4-hướng từ EntryCell trên lưới Floor \ Wall)
        if (map.IsStructurallyWalkable(plan.EntryCell))
        {
            BuildReachableCells(map, plan.EntryCell, result.ReachableCells);
        }

        for (int i = 0; i < plan.CandidateExitCells.Count; i++)
        {
            Vector3Int exitCell = plan.CandidateExitCells[i];
            if (result.ReachableCells.Contains(exitCell))
            {
                result.ValidExitCells.Add(exitCell);
            }
            else
            {
                result.Warnings.Add($"ExitCandidate {exitCell} không có đường đi từ EntryCell {plan.EntryCell}.");
            }
        }

        bool requiresExit = floorData.FloorType != MineFloorType.Reward;
        if (requiresExit && result.ValidExitCells.Count == 0)
        {
            result.Errors.Add($"Tầng {floorData.FloorNumber} ({mapData.MapId}) không có Exit nào kết nối tới EntryCell {plan.EntryCell}.");
        }

        if (floorData.HasRewardChest && plan.PlannedRewardChestCell.HasValue &&
            !result.ReachableCells.Contains(plan.PlannedRewardChestCell.Value))
        {
            result.Errors.Add($"RewardChestCell {plan.PlannedRewardChestCell.Value} không có đường đi từ EntryCell {plan.EntryCell}.");
        }

        // Quy tắc 8: Kiểm tra kết nối tới các điểm Rock/Ore/Enemy (đặc biệt chống softlock trên tầng ClearEnemies)
        if (result.ReachableCells.Count > 0)
        {
            for (int i = 0; i < plan.PlannedEnemyCells.Count; i++)
            {
                Vector3Int enemyCell = plan.PlannedEnemyCells[i];
                if (!result.ReachableCells.Contains(enemyCell))
                {
                    string msg = $"EnemyCell {enemyCell} nằm trong khu vực bị tường cô lập (không có đường đi từ Entry).";
                    if (floorData.FloorType == MineFloorType.ClearEnemies)
                    {
                        result.Errors.Add(msg);
                    }
                    else
                    {
                        result.Warnings.Add(msg);
                    }
                }
            }

            ValidateReachableSpawnGroup(map, map.RockPoints, "RockPoint", result.ReachableCells, result);
            ValidateReachableSpawnGroup(map, map.OrePoints, "OrePoint", result.ReachableCells, result);
            ValidateReachableSpawnGroup(map, map.EnemyPoints, "EnemyPoint", result.ReachableCells, result);
        }

        // Cảnh báo nếu số chốt bắt buộc (isRequired) vượt quá số lượng spawn tối đa của tầng
        WarnIfRequiredExceedsMax(map.RockPoints, floorData.RockCountRange.y, "Rock", floorData.FloorNumber, result);
        WarnIfRequiredExceedsMax(map.OrePoints, floorData.OreCountRange.y, "Ore", floorData.FloorNumber, result);
        WarnIfRequiredExceedsMax(map.EnemyPoints, floorData.EnemyCountRange.y, "Enemy", floorData.FloorNumber, result);

        result.IsValid = result.Errors.Count == 0;
        return result;
    }

    public static bool HasPath(MineMapInstance map, Vector3Int start, Vector3Int goal)
    {
        if (map == null || !map.IsStructurallyWalkable(start) || !map.IsStructurallyWalkable(goal))
        {
            return false;
        }

        HashSet<Vector3Int> reachable = new HashSet<Vector3Int>();
        BuildReachableCells(map, start, reachable);
        return reachable.Contains(goal);
    }

    public static bool TryFindNearestWalkableCell(
        MineMapInstance map,
        Vector3Int origin,
        HashSet<Vector3Int> excluded,
        int maxRadius,
        out Vector3Int result)
    {
        result = origin;
        if (map == null) return false;

        if (map.IsStructurallyWalkable(origin) && (excluded == null || !excluded.Contains(origin)))
        {
            return true;
        }

        for (int radius = 1; radius <= maxRadius; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (Mathf.Abs(x) != radius && Mathf.Abs(y) != radius) continue;

                    Vector3Int candidate = new Vector3Int(origin.x + x, origin.y + y, 0);
                    if (!map.IsStructurallyWalkable(candidate)) continue;
                    if (excluded != null && excluded.Contains(candidate)) continue;

                    result = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    private static void ValidateCellGroup(
        MineMapInstance map,
        List<Vector3Int> cells,
        string label,
        HashSet<Vector3Int> occupied,
        HashSet<Vector3Int> blockingCells,
        MineMapValidationResult result)
    {
        for (int i = 0; i < cells.Count; i++)
        {
            Vector3Int cell = cells[i];
            if (!map.IsStructurallyWalkable(cell))
            {
                result.Errors.Add($"{label}Cell {cell} không nằm trên ô đi được.");
                continue;
            }

            if (!occupied.Add(cell))
            {
                result.Errors.Add($"{label}Cell {cell} bị trùng vị trí với đối tượng khác.");
            }
            else
            {
                blockingCells.Add(cell);
            }
        }
    }

    private static void ValidateReachableSpawnGroup(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> points,
        string label,
        HashSet<Vector3Int> reachableCells,
        MineMapValidationResult result)
    {
        if (points == null) return;
        for (int i = 0; i < points.Count; i++)
        {
            MineSpawnPoint point = points[i];
            if (point == null) continue;
            Vector3Int cell = map.WorldToCell(point.transform.position);
            if (!map.IsStructurallyWalkable(cell))
            {
                result.Warnings.Add($"{label} '{point.name}' tại {cell} đang đè lên tường hoặc nằm ngoài sàn.");
            }
            else if (!reachableCells.Contains(cell))
            {
                result.Warnings.Add($"{label} '{point.name}' tại {cell} không có đường đi tới từ Entry.");
            }
        }
    }

    private static void WarnIfRequiredExceedsMax(
        IReadOnlyList<MineSpawnPoint> points,
        int floorMaxCount,
        string label,
        int floorNumber,
        MineMapValidationResult result)
    {
        if (floorMaxCount <= 0 || points == null) return;
        int requiredCount = 0;
        for (int i = 0; i < points.Count; i++)
        {
            if (points[i] != null && points[i].IsRequired) requiredCount++;
        }

        if (requiredCount > floorMaxCount)
        {
            result.Warnings.Add($"Tầng {floorNumber} có {requiredCount} điểm {label} isRequired nhưng chỉ spawn tối đa {floorMaxCount}.");
        }
    }

    private static void BuildReachableCells(MineMapInstance map, Vector3Int startCell, HashSet<Vector3Int> visited)
    {
        visited.Clear();
        BoundsInt bounds = map.FloorTilemap.cellBounds;
        Queue<Vector3Int> queue = new Queue<Vector3Int>();

        visited.Add(startCell);
        queue.Enqueue(startCell);

        while (queue.Count > 0)
        {
            Vector3Int current = queue.Dequeue();

            for (int i = 0; i < CardinalDirections.Length; i++)
            {
                Vector3Int next = current + CardinalDirections[i];
                if (!bounds.Contains(next)) continue;
                if (visited.Contains(next)) continue;
                if (!map.IsStructurallyWalkable(next)) continue;

                visited.Add(next);
                queue.Enqueue(next);
            }
        }
    }
}
