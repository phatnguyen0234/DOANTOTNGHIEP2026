using System.Collections.Generic;
using UnityEngine;

// Kết quả trả về sau khi MineMapGenerator khởi tạo xong một tầng.
public class MineGeneratedMapResult
{
    public bool Success;
    public bool UsedFallback;
    public MineMapInstance MapInstance;
    public Vector3 EntryWorldPosition;
    public readonly List<Vector3Int> ValidExitCells = new List<Vector3Int>();
    public MineSpawnPlan AppliedPlan;
    public MineMapValidationResult ValidationResult;
    public readonly List<Rock> SpawnedRocks = new List<Rock>();
    public readonly List<Rock> SpawnedOres = new List<Rock>();
    public readonly List<MineEnemy> SpawnedEnemies = new List<MineEnemy>();
    public MineRewardChest RewardChest;
}

// Chịu trách nhiệm Instantiate Mine Map Prefab, snap SpawnPoint vào Grid,
// kiểm định tính hợp lệ qua MineMapValidator (có Retry & Fallback) và sinh thực thể tầng.
public class MineMapGenerator : MonoBehaviour
{
    [Header("Container")]
    [Tooltip("Transform cha chứa Map Prefab đang hoạt động.")]
    [SerializeField] private Transform mapRootContainer;

    [Header("Validation & Retry")]
    [Tooltip("Số lần thử lập kế hoạch spawn tối đa trước khi dùng Fallback an toàn.")]
    [SerializeField, Min(1)] private int maxValidationRetries = 5;

    [Header("Reward Chest")]
    [Tooltip("Prefab rương thưởng. Để trống sẽ nạp từ Resources/" + RewardChestResourcePath + " (tạo bằng Tools → Mining → Build Reward Chest Prefab).")]
    [SerializeField] private MineRewardChest rewardChestPrefab;

    public const string RewardChestResourcePath = "Prefabs/Mining/MineRewardChest";

    private MineMapInstance currentMapInstance;

    public MineMapInstance CurrentMapInstance => currentMapInstance;

    public void ClearCurrentMap()
    {
        if (currentMapInstance != null)
        {
            Destroy(currentMapInstance.gameObject);
            currentMapInstance = null;
        }
    }

    public MineGeneratedMapResult GenerateFloor(MineFloorData floorData)
    {
        ClearCurrentMap();

        MineGeneratedMapResult result = new MineGeneratedMapResult();

        if (floorData == null || floorData.MapData == null || floorData.MapData.MapPrefab == null)
        {
            Debug.LogError("[MineMapGenerator] MineFloorData, MineMapData hoặc MapPrefab chưa được cấu hình!");
            result.Success = false;
            return result;
        }

        MineMapData mapData = floorData.MapData;
        Transform parent = mapRootContainer != null ? mapRootContainer : transform;

        // [MP-HOOK] BF-13: in co-op the mine scene is shifted away from the farm (zero offset in Play Solo).
        Vector3 mapOrigin = LocalAreaTransition.GetAreaOffset(gameObject.scene);
        currentMapInstance = Instantiate(mapData.MapPrefab, mapOrigin, Quaternion.identity, parent);
        currentMapInstance.name = $"{mapData.MapPrefab.name}_Floor{floorData.FloorNumber}";
        currentMapInstance.CollectSpawnPoints();

        // Giao diện khu vực (Earth/Ice/Lava): chỉ đổi hình/màu, không đổi ô đi được hay collider
        MineZoneThemeApplier.Apply(currentMapInstance, floorData.Theme, floorData.FloorNumber);

        result.MapInstance = currentMapInstance;

        MineSpawnPlan selectedPlan = null;
        MineMapValidationResult lastValidation = null;

        for (int attempt = 0; attempt < maxValidationRetries; attempt++)
        {
            MineSpawnPlan candidatePlan = BuildSpawnPlan(currentMapInstance, mapData, floorData);
            MineMapValidationResult validation = MineMapValidator.Validate(currentMapInstance, mapData, floorData, candidatePlan);
            lastValidation = validation;

            if (validation.IsValid)
            {
                selectedPlan = candidatePlan;
                break;
            }
        }

        if (selectedPlan == null)
        {
            result.UsedFallback = true;
            if (lastValidation != null && lastValidation.Errors.Count > 0)
            {
                Debug.LogError($"[MineMapGenerator] Map '{mapData.MapId}' (Tầng {floorData.FloorNumber}) thất bại validation sau {maxValidationRetries} lần. Lỗi: {string.Join(" | ", lastValidation.Errors)}. Kích hoạt Fallback an toàn!");
            }

            selectedPlan = BuildFallbackPlan(currentMapInstance);
            lastValidation = MineMapValidator.Validate(currentMapInstance, mapData, floorData, selectedPlan);
        }
        else if (lastValidation != null && lastValidation.Warnings.Count > 0)
        {
            Debug.LogWarning($"[MineMapGenerator] Cảnh báo tầng {floorData.FloorNumber}: {string.Join(" | ", lastValidation.Warnings)}");
        }

        result.AppliedPlan = selectedPlan;
        result.ValidationResult = lastValidation;
        // Spawn at the authored doorway. Keep the validated cell fallback for invalid markers.
        MineSpawnPoint entry = currentMapInstance.EntryPoint;
        result.EntryWorldPosition = entry != null && currentMapInstance.WorldToCell(entry.transform.position) == selectedPlan.EntryCell
            ? entry.transform.position
            : currentMapInstance.GetCellCenterWorld(selectedPlan.EntryCell);

        if (lastValidation != null && lastValidation.ValidExitCells.Count > 0)
        {
            result.ValidExitCells.AddRange(lastValidation.ValidExitCells);
        }
        else if (selectedPlan.CandidateExitCells.Count > 0)
        {
            result.ValidExitCells.AddRange(selectedPlan.CandidateExitCells);
        }

        // Sinh đá thường & quặng theo cấu hình MineFloorData
        if (!result.UsedFallback)
        {
            SpawnRocksForCells(
                currentMapInstance,
                selectedPlan.PlannedRockCells,
                floorData.RockPrefabs,
                floorData.RockDropTable,
                floorData.RockDurability,
                result.SpawnedRocks,
                extraOutput: null,
                usePrefabDurabilityAsMinimum: false);

            SpawnRocksForCells(
                currentMapInstance,
                selectedPlan.PlannedOreCells,
                floorData.OrePrefabs,
                floorData.OreDropTable,
                floorData.OreDurability,
                result.SpawnedRocks,
                extraOutput: result.SpawnedOres,
                usePrefabDurabilityAsMinimum: true);

            // Sinh quái vật hầm mỏ theo cấu hình MineFloorData (Phase 4)
            SpawnEnemiesForCells(
                currentMapInstance,
                selectedPlan.PlannedEnemyCells,
                floorData.EnemyPrefabs,
                floorData.EnemyDropTable,
                floorData.EnemyHpMultiplier,
                floorData.EnemyDamageMultiplier,
                result.SpawnedEnemies);

            // Sinh rương thưởng tại ô đã giữ chỗ trong kế hoạch (đã được Validator kiểm tra đi tới được)
            if (floorData.HasRewardChest && selectedPlan.PlannedRewardChestCell.HasValue)
            {
                result.RewardChest = SpawnRewardChest(currentMapInstance, selectedPlan.PlannedRewardChestCell.Value, floorData);
            }
        }

        result.Success = true;
        return result;
    }

    private MineSpawnPlan BuildSpawnPlan(MineMapInstance map, MineMapData mapData, MineFloorData floorData)
    {
        MineSpawnPlan plan = new MineSpawnPlan();
        HashSet<Vector3Int> reserved = new HashSet<Vector3Int>();

        // 1. Entry
        if (map.EntryPoint != null)
        {
            plan.EntryCell = map.WorldToCell(map.EntryPoint.transform.position);
        }
        else
        {
            plan.EntryCell = Vector3Int.zero;
        }
        reserved.Add(plan.EntryCell);

        // Chừa các ô kề quanh Entry để Player không bao giờ bị đá/quặng chặn kín cửa vào
        HashSet<Vector3Int> entryBufferCells = new HashSet<Vector3Int>
        {
            plan.EntryCell,
            plan.EntryCell + Vector3Int.down,
            plan.EntryCell + Vector3Int.up,
            plan.EntryCell + Vector3Int.left,
            plan.EntryCell + Vector3Int.right
        };

        // 2. ReturnDoor
        if (map.ReturnDoor != null)
        {
            Vector3Int doorCell = map.WorldToCell(map.ReturnDoor.transform.position);
            plan.ReturnDoorCell = doorCell;
            if (map.IsStructurallyWalkable(doorCell))
            {
                reserved.Add(doorCell);
            }
        }

        // 3. Exit candidates (snap + lọc trùng)
        HashSet<Vector3Int> seenExits = new HashSet<Vector3Int>();
        for (int i = 0; i < map.ExitPoints.Count; i++)
        {
            Vector3Int cell = map.WorldToCell(map.ExitPoints[i].transform.position);
            if (map.IsStructurallyWalkable(cell) && seenExits.Add(cell))
            {
                plan.CandidateExitCells.Add(cell);
            }
        }

        // 4. RewardChest (nếu tầng có rương thưởng)
        if (floorData.HasRewardChest && map.RewardChestPoints.Count > 0)
        {
            Vector3Int chestCell = map.WorldToCell(map.RewardChestPoints[0].transform.position);
            if (map.IsStructurallyWalkable(chestCell) && reserved.Add(chestCell))
            {
                plan.PlannedRewardChestCell = chestCell;
            }
        }

        // 5. Chọn ngẫu nhiên Rock cells
        int rockTargetCount = Random.Range(floorData.RockCountRange.x, floorData.RockCountRange.y + 1);
        PickRandomCells(map, map.RockPoints, rockTargetCount, reserved, entryBufferCells, plan.PlannedRockCells);

        // 6. Chọn ngẫu nhiên Ore cells
        int oreTargetCount = Random.Range(floorData.OreCountRange.x, floorData.OreCountRange.y + 1);
        PickRandomCells(map, map.OrePoints, oreTargetCount, reserved, entryBufferCells, plan.PlannedOreCells);

        // 7. Chọn ngẫu nhiên Enemy cells (lọc SafeZone quanh Entry)
        int enemyTargetCount = Random.Range(floorData.EnemyCountRange.x, floorData.EnemyCountRange.y + 1);
        PickRandomEnemyCells(map, map.EnemyPoints, enemyTargetCount, plan.EntryCell, mapData.SafeZoneRadius, reserved, plan.PlannedEnemyCells);

        return plan;
    }

    private MineSpawnPlan BuildFallbackPlan(MineMapInstance map)
    {
        MineSpawnPlan fallback = new MineSpawnPlan();

        Vector3Int rawEntry = map.EntryPoint != null
            ? map.WorldToCell(map.EntryPoint.transform.position)
            : Vector3Int.zero;

        if (!map.IsStructurallyWalkable(rawEntry))
        {
            MineMapValidator.TryFindNearestWalkableCell(map, rawEntry, null, 12, out rawEntry);
        }

        fallback.EntryCell = rawEntry;

        HashSet<Vector3Int> excluded = new HashSet<Vector3Int> { rawEntry };
        if (MineMapValidator.TryFindNearestWalkableCell(map, rawEntry + Vector3Int.down, excluded, 8, out Vector3Int fallbackExit))
        {
            fallback.CandidateExitCells.Add(fallbackExit);
        }

        return fallback;
    }

    private static void PickRandomCells(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> sourcePoints,
        int targetCount,
        HashSet<Vector3Int> reserved,
        HashSet<Vector3Int> avoidCells,
        List<Vector3Int> output)
    {
        if (targetCount <= 0 || sourcePoints == null || sourcePoints.Count == 0) return;

        List<Vector3Int> requiredCandidates = new List<Vector3Int>();
        List<Vector3Int> optionalCandidates = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        // Pass 0: ưu tiên các điểm chốt chặn (isRequired = true), Pass 1: các điểm tùy chọn
        for (int pass = 0; pass < 2; pass++)
        {
            bool wantRequired = pass == 0;
            for (int i = 0; i < sourcePoints.Count; i++)
            {
                MineSpawnPoint point = sourcePoints[i];
                if (point == null || point.IsRequired != wantRequired) continue;

                Vector3Int cell = map.WorldToCell(point.transform.position);
                if (!map.IsStructurallyWalkable(cell)) continue;
                if (reserved.Contains(cell)) continue;
                if (avoidCells != null && avoidCells.Contains(cell)) continue;
                if (!seen.Add(cell)) continue;

                if (wantRequired) requiredCandidates.Add(cell);
                else optionalCandidates.Add(cell);
            }
        }

        Shuffle(requiredCandidates);
        Shuffle(optionalCandidates);

        int remaining = targetCount;
        int reqCount = Mathf.Min(remaining, requiredCandidates.Count);
        for (int i = 0; i < reqCount; i++)
        {
            Vector3Int picked = requiredCandidates[i];
            reserved.Add(picked);
            output.Add(picked);
        }
        remaining -= reqCount;

        int optCount = Mathf.Min(remaining, optionalCandidates.Count);
        for (int i = 0; i < optCount; i++)
        {
            Vector3Int picked = optionalCandidates[i];
            reserved.Add(picked);
            output.Add(picked);
        }
    }

    private static void PickRandomEnemyCells(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> sourcePoints,
        int targetCount,
        Vector3Int entryCell,
        float safeZoneRadius,
        HashSet<Vector3Int> reserved,
        List<Vector3Int> output)
    {
        if (targetCount <= 0 || sourcePoints == null || sourcePoints.Count == 0) return;

        Vector3 entryWorld = map.GetCellCenterWorld(entryCell);
        List<Vector3Int> requiredCandidates = new List<Vector3Int>();
        List<Vector3Int> optionalCandidates = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        // Pass 0: ưu tiên các chốt quái canh hành lang (isRequired = true), Pass 1: điểm quái ngẫu nhiên
        for (int pass = 0; pass < 2; pass++)
        {
            bool wantRequired = pass == 0;
            for (int i = 0; i < sourcePoints.Count; i++)
            {
                MineSpawnPoint point = sourcePoints[i];
                if (point == null || point.IsRequired != wantRequired) continue;

                Vector3Int cell = map.WorldToCell(point.transform.position);
                if (!map.IsStructurallyWalkable(cell)) continue;
                if (reserved.Contains(cell)) continue;
                if (!seen.Add(cell)) continue;

                Vector3 world = map.GetCellCenterWorld(cell);
                if (Vector2.Distance(entryWorld, world) <= safeZoneRadius) continue;

                if (wantRequired) requiredCandidates.Add(cell);
                else optionalCandidates.Add(cell);
            }
        }

        Shuffle(requiredCandidates);
        Shuffle(optionalCandidates);

        int remaining = targetCount;
        int reqCount = Mathf.Min(remaining, requiredCandidates.Count);
        for (int i = 0; i < reqCount; i++)
        {
            Vector3Int picked = requiredCandidates[i];
            reserved.Add(picked);
            output.Add(picked);
        }
        remaining -= reqCount;

        int optCount = Mathf.Min(remaining, optionalCandidates.Count);
        for (int i = 0; i < optCount; i++)
        {
            Vector3Int picked = optionalCandidates[i];
            reserved.Add(picked);
            output.Add(picked);
        }
    }

    private static void SpawnRocksForCells(
        MineMapInstance map,
        List<Vector3Int> cells,
        Rock[] prefabs,
        DropTable dropTableOverride,
        int durability,
        List<Rock> spawnedOutput,
        List<Rock> extraOutput,
        bool usePrefabDurabilityAsMinimum)
    {
        if (prefabs == null || prefabs.Length == 0 || cells == null || cells.Count == 0) return;

        for (int i = 0; i < cells.Count; i++)
        {
            Rock prefab = prefabs[Random.Range(0, prefabs.Length)];
            if (prefab == null) continue;

            Vector3 worldPos = map.GetCellCenterWorld(cells[i]);
            Rock instance = Instantiate(prefab, worldPos, Quaternion.identity, map.transform);
            // Quặng: độ bền của prefab là mức tối thiểu (quặng quý cứng hơn quặng thường trên cùng tầng)
            int finalDurability = usePrefabDurabilityAsMinimum ? Mathf.Max(durability, prefab.MaxHp) : durability;
            instance.Configure(dropTableOverride, finalDurability);

            spawnedOutput?.Add(instance);
            extraOutput?.Add(instance);
        }
    }

    private static void SpawnEnemiesForCells(
        MineMapInstance map,
        List<Vector3Int> cells,
        GameObject[] prefabs,
        DropTable dropTableOverride,
        float hpMultiplier,
        float damageMultiplier,
        List<MineEnemy> spawnedOutput)
    {
        if (prefabs == null || prefabs.Length == 0 || cells == null || cells.Count == 0) return;

        List<GameObject> validPrefabs = new List<GameObject>(prefabs.Length);
        for (int i = 0; i < prefabs.Length; i++)
        {
            if (prefabs[i] != null && prefabs[i].GetComponent<MineEnemy>() != null)
            {
                validPrefabs.Add(prefabs[i]);
            }
        }

        if (validPrefabs.Count == 0) return;

        for (int i = 0; i < cells.Count; i++)
        {
            GameObject prefab = validPrefabs[Random.Range(0, validPrefabs.Count)];
            Vector3 worldPos = map.GetCellCenterWorld(cells[i]);
            GameObject instanceGo = Instantiate(prefab, worldPos, Quaternion.identity, map.transform);

            if (instanceGo.TryGetComponent<MineEnemy>(out MineEnemy enemy))
            {
                enemy.SetDifficulty(hpMultiplier, damageMultiplier);
                enemy.Configure(dropTableOverride, worldPos);
                spawnedOutput?.Add(enemy);
            }
        }
    }

    // Sinh rương thưởng làm con của map (tự hủy cùng map khi đổi tầng)
    private MineRewardChest SpawnRewardChest(MineMapInstance map, Vector3Int cell, MineFloorData floorData)
    {
        if (rewardChestPrefab == null)
        {
            rewardChestPrefab = Resources.Load<MineRewardChest>(RewardChestResourcePath);
        }

        if (rewardChestPrefab == null)
        {
            Debug.LogWarning($"[MineMapGenerator] Tầng {floorData.FloorNumber} có rương thưởng nhưng chưa có prefab (Resources/{RewardChestResourcePath}). Hãy chạy Tools → Mining → Build Reward Chest Prefab.");
            return null;
        }

        Vector3 worldPos = map.GetCellCenterWorld(cell);
        MineRewardChest chest = Instantiate(rewardChestPrefab, worldPos, Quaternion.identity, map.transform);
        chest.Initialize(floorData.FloorNumber, floorData.FixedRewards);
        return chest;
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
