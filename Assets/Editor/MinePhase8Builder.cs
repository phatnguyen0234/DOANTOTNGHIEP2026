using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Công cụ Editor Phase 8 – Mở rộng hầm mỏ lên 120 tầng theo 3 khu vực (Earth 1–40, Ice 41–80, Lava 81–120).
// - ĐẦU VÀO: 3 asset MineZoneData trong Assets/Data/Mining/Zones (tự tạo với giá trị gợi ý nếu chưa có;
//   asset đã tồn tại thì KHÔNG bị ghi đè để giữ chỉnh sửa của designer).
// - ĐẦU RA: MineFloor_11..120 (ghi đè mỗi lần chạy) + MineFloorDatabase (10 tầng thủ công của Phase 7 + tầng sinh ra,
//   mốc thang máy 1, 5, 10, ...). Tầng 1–10 giữ nguyên số liệu cân bằng của Phase 7.
// - Giao diện (P2): 3 asset MineZoneTheme (MineTheme_Earth/Ice/Lava) cũng là ĐẦU VÀO, chỉ seed khi chưa có;
//   khu vực chưa gán theme sẽ được gán theme tương ứng. Theme được chép vào mọi tầng, kể cả tầng 1–10
//   (chỉ ghi field zone/theme, không đổi số liệu Phase 7).
// - Chạy lại nhiều lần an toàn (tìm-hoặc-tạo asset). Thứ tự: Phase 7 → Phase 8.
public static class MinePhase8Builder
{
    private const string ZoneFolder = "Assets/Data/Mining/Zones";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";
    private const string MapDataFolder = "Assets/Data/Mining/Maps";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";

    private const string DropTableMonsterPath = "Assets/Data/DropTables/Foraging/DropTable_Monster_Common.asset";

    private const string TilesetFolder = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset";
    private const string CavesSheetPath = TilesetFolder + "/Caves.png";
    private const string WinterSheetPath = TilesetFolder + "/Tileset Grass Winter.png";

    // Dải sprite pha lê trong suốt (7 ô liên tiếp) của từng màu trên Caves.png
    private const int CrystalOrangeStart = 416;
    private const int CrystalGoldStart = 430;
    private const int CrystalRedStart = 718;
    private const int CrystalBlueStart = 999;
    private const int CrystalBlackStart = 1006;
    private const int CrystalWhiteStart = 1198;
    private const int CrystalTilesPerColor = 7;
    private const string SnowFloorSpriteName = "Tileset Grass Winter_55";

    private static readonly string[] BasicRockPrefabPaths =
    {
        "Assets/Prefabs/Rock/Ground stones.prefab",
        "Assets/Prefabs/Rock/Ground stones_1.prefab",
        "Assets/Prefabs/Rock/Ground stones_2.prefab",
        "Assets/Prefabs/Rock/Ground stones_3.prefab"
    };

    // Số tầng thiết kế thủ công ở Phase 7; Phase 8 không chạm vào các tầng này.
    private const int HandcraftedFloorCount = 10;
    private const int ElevatorInterval = 5;
    private const int StressRunsPerFloor = 5;

    // Phiên bản nội dung khu vực: 1 = P1 (placeholder), 2 = P3 (quặng & khoáng vật), 3 = P4 (roster quái theo khu),
    // 4 = P5 (cân bằng hệ số độ khó theo MineBalanceReport).
    // Khu vực có seedVersion thấp hơn được nâng cấp phần tương ứng MỘT lần, sau đó giữ nguyên chỉnh sửa của designer.
    private const int OreContentVersion = 2;
    private const int EnemyContentVersion = 3;
    private const int BalanceContentVersion = 4;
    private const int ZoneContentVersion = BalanceContentVersion;

    // Nội dung quặng P3 và roster quái P4, nạp ở đầu mỗi lượt build
    private static MineOreContentBuilder.OreContent ores;
    private static MineEnemyRosterBuilder.Roster enemies;

    // Mức chuẩn số lượng theo layout (lấy từ các tầng đã cân bằng của Phase 7), sau đó nội suy theo khu vực.
    // Số đá đã nâng ~x1.5 so với bản cân bằng gốc; vẫn nằm dưới sức chứa RockPoint của từng prefab.
    private struct LayoutBaseline
    {
        public Vector2Int Rocks;
        public Vector2Int Ores;
        public Vector2Int Enemies;

        public LayoutBaseline(Vector2Int rocks, Vector2Int ores, Vector2Int enemies)
        {
            Rocks = rocks;
            Ores = ores;
            Enemies = enemies;
        }
    }

    private static readonly Dictionary<MineMapLayoutType, LayoutBaseline> Baselines = new Dictionary<MineMapLayoutType, LayoutBaseline>
    {
        { MineMapLayoutType.OpenChamber,    new LayoutBaseline(new Vector2Int(21, 27), new Vector2Int(4, 6),   new Vector2Int(2, 3)) },
        { MineMapLayoutType.NarrowCorridor, new LayoutBaseline(new Vector2Int(24, 33), new Vector2Int(5, 8),   new Vector2Int(2, 3)) },
        { MineMapLayoutType.BranchingPaths, new LayoutBaseline(new Vector2Int(33, 42), new Vector2Int(8, 12),  new Vector2Int(4, 6)) },
        { MineMapLayoutType.OreChamber,     new LayoutBaseline(new Vector2Int(30, 39), new Vector2Int(14, 18), new Vector2Int(5, 7)) },
        { MineMapLayoutType.MonsterDen,     new LayoutBaseline(new Vector2Int(18, 24), new Vector2Int(4, 6),   new Vector2Int(5, 7)) },
        { MineMapLayoutType.RewardChamber,  new LayoutBaseline(Vector2Int.zero,        Vector2Int.zero,        Vector2Int.zero) }
    };

    // Sức chứa SpawnPoint của từng prefab bản đồ (đếm một lần mỗi lượt build).
    private struct MapCapacity
    {
        public int Rocks;
        public int Ores;
        public int Enemies;
        public int RequiredRocks;
        public int RequiredOres;
        public int RequiredEnemies;
    }

    [MenuItem("Tools/Mining/Build Phase 8 Zones (120 Floors)")]
    public static void BuildPhase8Zones()
    {
        EnsureFolder(ZoneFolder);
        EnsureFolder(FloorDataFolder);

        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            Debug.LogError("[MinePhase8Builder] Chưa có MineFloorDatabase. Hãy chạy 'Tools/Mining/Build Phase 7 Content' trước!");
            return;
        }

        // 1. Giữ lại 10 tầng thủ công của Phase 7
        List<MineFloorData> floors = new List<MineFloorData>();
        for (int i = 0; i < db.Floors.Count; i++)
        {
            MineFloorData floor = db.Floors[i];
            if (floor != null && floor.FloorNumber <= HandcraftedFloorCount) floors.Add(floor);
        }

        if (floors.Count < HandcraftedFloorCount)
        {
            Debug.LogError($"[MinePhase8Builder] MineFloorDatabase chỉ có {floors.Count}/{HandcraftedFloorCount} tầng thủ công. Hãy chạy Phase 7 trước!");
            return;
        }

        // 2. Quặng & khoáng vật (P3) rồi tìm-hoặc-tạo 3 khu vực và giao diện của chúng
        ores = MineOreContentBuilder.EnsureOreContent();
        enemies = MineEnemyRosterBuilder.EnsureRoster();

        List<MineZoneData> zones = new List<MineZoneData>
        {
            LoadOrSeedZone("MineZone_Earth", SeedEarth, ApplyEarthOres, ApplyEarthEnemies, ApplyEarthBalance),
            LoadOrSeedZone("MineZone_Ice", SeedIce, ApplyIceOres, ApplyIceEnemies, ApplyIceBalance),
            LoadOrSeedZone("MineZone_Lava", SeedLava, ApplyLavaOres, ApplyLavaEnemies, ApplyLavaBalance)
        };

        EnsureZoneTheme(zones[0], LoadOrSeedTheme("MineTheme_Earth", SeedEarthTheme));
        EnsureZoneTheme(zones[1], LoadOrSeedTheme("MineTheme_Ice", SeedIceTheme));
        EnsureZoneTheme(zones[2], LoadOrSeedTheme("MineTheme_Lava", SeedLavaTheme));

        if (!ValidateZones(zones)) return;

        // Tầng thủ công 1–10: chỉ gắn khu vực + theme, giữ nguyên số liệu Phase 7
        for (int i = 0; i < floors.Count; i++)
        {
            MineZoneData handZone = FindZone(zones, floors[i].FloorNumber);
            if (handZone != null) AssignZoneAndTheme(floors[i], handZone);
        }

        // 3. Sinh tầng HandcraftedFloorCount+1 .. tầng cuối của khu vực sâu nhất
        Dictionary<MineMapData, MapCapacity> capacityCache = new Dictionary<MineMapData, MapCapacity>();
        int maxFloor = 0;
        for (int i = 0; i < zones.Count; i++) maxFloor = Mathf.Max(maxFloor, zones[i].EndFloor);

        int generated = 0;
        for (int floorNumber = HandcraftedFloorCount + 1; floorNumber <= maxFloor; floorNumber++)
        {
            MineZoneData zone = FindZone(zones, floorNumber);
            if (zone == null)
            {
                Debug.LogError($"[MinePhase8Builder] Tầng {floorNumber} không thuộc khu vực nào. Kiểm tra startFloor/endFloor của các MineZoneData.");
                return;
            }

            MineFloorData floor = BuildFloor(floorNumber, zone, capacityCache);
            if (floor == null) return;

            floors.Add(floor);
            generated++;
        }

        // 4. Mốc thang máy: tầng 1 và mỗi ElevatorInterval tầng
        List<int> milestones = new List<int> { 1 };
        for (int f = ElevatorInterval; f <= maxFloor; f += ElevatorInterval) milestones.Add(f);

        SaveFloorDatabase(db, floors, milestones);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"<color=green>[MinePhase8Builder]</color> Đã sinh {generated} tầng ({HandcraftedFloorCount + 1}–{maxFloor}) cho {zones.Count} khu vực; MineFloorDatabase có {floors.Count} tầng, {milestones.Count} mốc thang máy.");

        // 5. Kiểm tra ngẫu nhiên các tầng vừa sinh
        int fails = MinePhase7Builder.RunStressValidation(HandcraftedFloorCount + 1, maxFloor, StressRunsPerFloor);
        if (fails > 0)
        {
            Debug.LogError($"[MinePhase8Builder] Stress validation có {fails} lượt FAIL. Xem log chi tiết phía trên.");
        }

        // 6. Báo cáo cân bằng (P5) với trang bị kỳ vọng theo chặng tầng
        MineBalanceReport.Run();
    }

    #region Floor Generation

    private static MineFloorData BuildFloor(int floorNumber, MineZoneData zone, Dictionary<MineMapData, MapCapacity> capacityCache)
    {
        float t = zone.GetProgress(floorNumber);
        bool isSafe = zone.IsSafeFloor(floorNumber);
        bool isElevator = floorNumber % ElevatorInterval == 0;

        MineMapData map = isSafe ? zone.SafeMap : zone.GetLayoutForFloor(floorNumber);
        if (map == null || map.MapPrefab == null)
        {
            Debug.LogError($"[MinePhase8Builder] Tầng {floorNumber} ({zone.Zone}) không có bản đồ hợp lệ (safe={isSafe}).");
            return null;
        }

        string path = $"{FloorDataFolder}/MineFloor_{floorNumber:00}.asset";
        MineFloorData floor = AssetDatabase.LoadAssetAtPath<MineFloorData>(path);
        if (floor == null)
        {
            floor = ScriptableObject.CreateInstance<MineFloorData>();
            AssetDatabase.CreateAsset(floor, path);
        }

        SerializedObject so = new SerializedObject(floor);
        so.FindProperty("floorNumber").intValue = floorNumber;
        so.FindProperty("zone").enumValueIndex = (int)zone.Zone;
        so.FindProperty("theme").objectReferenceValue = zone.Theme;
        so.FindProperty("mapData").objectReferenceValue = map;
        so.FindProperty("isElevatorCheckpoint").boolValue = isElevator;
        // Rương thưởng chỉ ở tầng an toàn (bản đồ RewardChamber có RewardChestPoint) có trong MineRewardTable
        bool hasReward = isSafe && MineRewardTable.HasRewards(floorNumber);
        so.FindProperty("hasRewardChest").boolValue = hasReward;
        MineRewardTable.Write(so.FindProperty("fixedRewards"), hasReward ? MineRewardTable.Build(floorNumber) : null);

        if (isSafe)
        {
            // Tầng an toàn giống tầng 5 của Phase 7: không đá, không quái, lối xuống mở ngay
            so.FindProperty("floorType").enumValueIndex = (int)MineFloorType.Safe;
            so.FindProperty("rockCountRange").vector2IntValue = Vector2Int.zero;
            so.FindProperty("oreCountRange").vector2IntValue = Vector2Int.zero;
            so.FindProperty("enemyCountRange").vector2IntValue = Vector2Int.zero;
            WriteObjectArray(so.FindProperty("rockPrefabs"), Array.Empty<Rock>());
            so.FindProperty("rockDropTable").objectReferenceValue = null;
            so.FindProperty("rockDurability").intValue = 1;
            WriteObjectArray(so.FindProperty("orePrefabs"), Array.Empty<Rock>());
            so.FindProperty("oreDropTable").objectReferenceValue = null;
            so.FindProperty("oreDurability").intValue = 1;
            WriteObjectArray(so.FindProperty("enemyPrefabs"), Array.Empty<GameObject>());
            so.FindProperty("enemyDropTable").objectReferenceValue = null;
            so.FindProperty("enemyHpMultiplier").floatValue = 1f;
            so.FindProperty("enemyDamageMultiplier").floatValue = 1f;
            so.FindProperty("exitCondition").enumValueIndex = (int)MineExitConditionType.Immediate;
            so.FindProperty("exitChancePerRock").floatValue = 1f;
            so.FindProperty("guaranteedExitAfterRocksBroken").intValue = 1;
        }
        else
        {
            MapCapacity cap = GetCapacity(map, capacityCache);
            LayoutBaseline baseline = Baselines.TryGetValue(map.LayoutType, out LayoutBaseline b)
                ? b
                : Baselines[MineMapLayoutType.OpenChamber];

            Vector2Int rocks = ClampRange(baseline.Rocks, cap.RequiredRocks, cap.Rocks);

            float oreDensity = Mathf.Lerp(zone.OreDensityStartEnd.x, zone.OreDensityStartEnd.y, t);
            Vector2Int ores = ClampRange(
                new Vector2Int(Mathf.RoundToInt(baseline.Ores.x * oreDensity), Mathf.RoundToInt(baseline.Ores.y * oreDensity)),
                cap.RequiredOres, cap.Ores);

            GameObject[] enemyPrefabs = zone.GetEnemyPrefabs(floorNumber) ?? Array.Empty<GameObject>();
            Vector2Int enemies = Vector2Int.zero;
            if (enemyPrefabs.Length > 0)
            {
                int bonus = Mathf.RoundToInt(Mathf.Lerp(zone.EnemyCountBonusStartEnd.x, zone.EnemyCountBonusStartEnd.y, t));
                enemies = ClampRange(baseline.Enemies + new Vector2Int(bonus, bonus), cap.RequiredEnemies, cap.Enemies);
            }

            MineZoneOreTier oreTier = zone.GetOreTier(floorNumber);
            Rock[] orePrefabs = oreTier != null && oreTier.orePrefabs != null ? oreTier.orePrefabs : Array.Empty<Rock>();
            if (orePrefabs.Length == 0) ores = Vector2Int.zero;

            int rockDurability = Mathf.RoundToInt(Mathf.Lerp(zone.RockDurabilityStartEnd.x, zone.RockDurabilityStartEnd.y, t));
            float exitChance = Mathf.Lerp(zone.ExitChanceStartEnd.x, zone.ExitChanceStartEnd.y, t);
            int guaranteedExit = Mathf.RoundToInt(Mathf.Lerp(zone.GuaranteedExitStartEnd.x, zone.GuaranteedExitStartEnd.y, t));
            // Không đòi phá nhiều đá hơn số đá tối thiểu có trên tầng (tránh kẹt lối xuống)
            if (rocks.x > 0) guaranteedExit = Mathf.Clamp(guaranteedExit, 1, rocks.x);

            so.FindProperty("floorType").enumValueIndex = (int)MineFloorType.Normal;
            so.FindProperty("rockCountRange").vector2IntValue = rocks;
            so.FindProperty("oreCountRange").vector2IntValue = ores;
            so.FindProperty("enemyCountRange").vector2IntValue = enemies;

            WriteObjectArray(so.FindProperty("rockPrefabs"), zone.RockPrefabs ?? Array.Empty<Rock>());
            so.FindProperty("rockDropTable").objectReferenceValue = zone.RockDropTable;
            so.FindProperty("rockDurability").intValue = Mathf.Max(1, rockDurability);

            WriteObjectArray(so.FindProperty("orePrefabs"), orePrefabs);
            so.FindProperty("oreDropTable").objectReferenceValue = oreTier != null ? oreTier.oreDropTable : null;
            so.FindProperty("oreDurability").intValue = oreTier != null ? Mathf.Max(1, oreTier.oreDurability) : 1;

            WriteObjectArray(so.FindProperty("enemyPrefabs"), enemyPrefabs);
            so.FindProperty("enemyDropTable").objectReferenceValue = zone.EnemyDropTable;
            so.FindProperty("enemyHpMultiplier").floatValue =
                (float)Math.Round(Mathf.Lerp(zone.EnemyHpMultiplierStartEnd.x, zone.EnemyHpMultiplierStartEnd.y, t), 2);
            so.FindProperty("enemyDamageMultiplier").floatValue =
                (float)Math.Round(Mathf.Lerp(zone.EnemyDamageMultiplierStartEnd.x, zone.EnemyDamageMultiplierStartEnd.y, t), 2);

            so.FindProperty("exitCondition").enumValueIndex = (int)MineExitConditionType.BreakRocksChance;
            so.FindProperty("exitChancePerRock").floatValue = (float)Math.Round(exitChance, 3);
            so.FindProperty("guaranteedExitAfterRocksBroken").intValue = Mathf.Max(1, guaranteedExit);
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor);
        return floor;
    }

    private static void AssignZoneAndTheme(MineFloorData floor, MineZoneData zone)
    {
        SerializedObject so = new SerializedObject(floor);
        so.FindProperty("zone").enumValueIndex = (int)zone.Zone;
        so.FindProperty("theme").objectReferenceValue = zone.Theme;
        if (so.ApplyModifiedPropertiesWithoutUndo()) EditorUtility.SetDirty(floor);
    }

    // Giữ khoảng [min, max] trong sức chứa SpawnPoint và không thấp hơn số điểm bắt buộc (chốt chặn isRequired).
    private static Vector2Int ClampRange(Vector2Int range, int required, int capacity)
    {
        int max = Mathf.Min(range.y, capacity);
        int min = Mathf.Min(Mathf.Max(range.x, required), max);
        max = Mathf.Max(min, max);
        return new Vector2Int(Mathf.Max(0, min), Mathf.Max(0, max));
    }

    private static MapCapacity GetCapacity(MineMapData map, Dictionary<MineMapData, MapCapacity> cache)
    {
        if (cache.TryGetValue(map, out MapCapacity cached)) return cached;

        MapCapacity cap = new MapCapacity();
        MineSpawnPoint[] points = map.MapPrefab.GetComponentsInChildren<MineSpawnPoint>(true);
        for (int i = 0; i < points.Length; i++)
        {
            MineSpawnPoint p = points[i];
            switch (p.PointType)
            {
                case MineSpawnPointType.Rock:
                    cap.Rocks++;
                    if (p.IsRequired) cap.RequiredRocks++;
                    break;
                case MineSpawnPointType.Ore:
                    cap.Ores++;
                    if (p.IsRequired) cap.RequiredOres++;
                    break;
                case MineSpawnPointType.Enemy:
                    cap.Enemies++;
                    if (p.IsRequired) cap.RequiredEnemies++;
                    break;
            }
        }

        cache[map] = cap;
        return cap;
    }

    private static MineZoneData FindZone(List<MineZoneData> zones, int floorNumber)
    {
        for (int i = 0; i < zones.Count; i++)
        {
            if (zones[i] != null && zones[i].ContainsFloor(floorNumber)) return zones[i];
        }
        return null;
    }

    private static bool ValidateZones(List<MineZoneData> zones)
    {
        bool ok = true;
        for (int i = 0; i < zones.Count; i++)
        {
            MineZoneData z = zones[i];
            if (z == null)
            {
                Debug.LogError("[MinePhase8Builder] Không tạo/đọc được MineZoneData.");
                return false;
            }

            if (z.LayoutCycle == null || z.LayoutCycle.Count == 0)
            {
                Debug.LogError($"[MinePhase8Builder] {z.name}: layoutCycle rỗng.");
                ok = false;
            }

            if (z.SafeFloorInterval > 0 && z.SafeMap == null)
            {
                Debug.LogError($"[MinePhase8Builder] {z.name}: bật tầng an toàn nhưng thiếu safeMap.");
                ok = false;
            }

            for (int j = i + 1; j < zones.Count; j++)
            {
                MineZoneData o = zones[j];
                if (o != null && z.StartFloor <= o.EndFloor && o.StartFloor <= z.EndFloor)
                {
                    Debug.LogError($"[MinePhase8Builder] Dải tầng của {z.name} và {o.name} bị chồng nhau.");
                    ok = false;
                }
            }
        }
        return ok;
    }

    private static void SaveFloorDatabase(MineFloorDatabase db, List<MineFloorData> floors, List<int> milestones)
    {
        floors.Sort((a, b) => a.FloorNumber.CompareTo(b.FloorNumber));

        SerializedObject so = new SerializedObject(db);
        SerializedProperty floorsProp = so.FindProperty("floors");
        floorsProp.ClearArray();
        for (int i = 0; i < floors.Count; i++)
        {
            floorsProp.InsertArrayElementAtIndex(i);
            floorsProp.GetArrayElementAtIndex(i).objectReferenceValue = floors[i];
        }

        SerializedProperty elvProp = so.FindProperty("elevatorMilestones");
        elvProp.ClearArray();
        for (int i = 0; i < milestones.Count; i++)
        {
            elvProp.InsertArrayElementAtIndex(i);
            elvProp.GetArrayElementAtIndex(i).intValue = milestones[i];
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(db);
    }

    #endregion

    #region Zone Seeds
    // Giá trị gợi ý ban đầu, chỉ áp khi asset khu vực CHƯA tồn tại; phần quặng/đá còn được nâng cấp
    // một lần theo ZoneContentVersion. P4 (quái mới) sẽ thay placeholder quái bên dưới.

    private static MineZoneData LoadOrSeedZone(
        string assetName,
        Action<SerializedObject> seed,
        Action<SerializedObject> applyOres,
        Action<SerializedObject> applyEnemies,
        Action<SerializedObject> applyBalance)
    {
        string path = $"{ZoneFolder}/{assetName}.asset";
        MineZoneData zone = AssetDatabase.LoadAssetAtPath<MineZoneData>(path);
        bool created = zone == null;

        if (!created && zone.SeedVersion >= ZoneContentVersion) return zone;

        int fromVersion = created ? 0 : zone.SeedVersion;
        if (created)
        {
            zone = ScriptableObject.CreateInstance<MineZoneData>();
            AssetDatabase.CreateAsset(zone, path);
        }

        SerializedObject so = new SerializedObject(zone);
        List<string> upgraded = new List<string>();
        if (created) seed(so);
        if (fromVersion < OreContentVersion) { applyOres(so); upgraded.Add("quặng/đá"); }
        if (fromVersion < EnemyContentVersion) { applyEnemies(so); upgraded.Add("quái"); }
        if (fromVersion < BalanceContentVersion) { applyBalance(so); upgraded.Add("cân bằng"); }
        so.FindProperty("seedVersion").intValue = ZoneContentVersion;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(zone);

        Debug.Log(created
            ? $"[MinePhase8Builder] Đã tạo khu vực mới '{path}' với giá trị gợi ý."
            : $"[MinePhase8Builder] Đã nâng cấp {string.Join(" + ", upgraded)} của '{path}' lên nội dung v{ZoneContentVersion} (các field khác giữ nguyên).");
        return zone;
    }

    // P5 – Hệ số độ khó đã cân bằng bằng mô hình MineBalanceReport (số nhát giết quái 2–7, số đòn chịu được ≥ 6)
    // với trang bị kỳ vọng: Đồng → Sắt (Earth), Frost từ tầng 51 (Ice), Crimson giáp → Obsidian từ 101 (Lava).
    private static void ApplyBalance(SerializedObject so, Vector2 hp, Vector2 dmg, Vector2Int enemyBonus)
    {
        so.FindProperty("enemyHpMultiplierStartEnd").vector2Value = hp;
        so.FindProperty("enemyDamageMultiplierStartEnd").vector2Value = dmg;
        so.FindProperty("enemyCountBonusStartEnd").vector2IntValue = enemyBonus;
    }

    // Earth: sát thương đầu khu 1.0 → 1.1 để tầng 11–20 bớt nhàm (trước đó chịu 15–22 đòn)
    private static void ApplyEarthBalance(SerializedObject so) =>
        ApplyBalance(so, new Vector2(1.0f, 2.0f), new Vector2(1.1f, 1.6f), new Vector2Int(0, 2));

    // Ice: máu 2.2–3.6 → 2.4–4.4 vì kiếm Frost (64) giết quái quá nhanh; bớt 1 quái cuối khu
    private static void ApplyIceBalance(SerializedObject so) =>
        ApplyBalance(so, new Vector2(2.4f, 4.4f), new Vector2(1.7f, 2.4f), new Vector2Int(1, 2));

    // Lava: máu 3.8–6.0 → 4.4–6.4 để không tụt so với cuối Ice; sát thương 2.5–3.5 → 2.4–3.1 và bớt 1 quái
    // vì cuối khu người chơi chỉ chịu được 5 đòn giữa 7–11 quái
    private static void ApplyLavaBalance(SerializedObject so) =>
        ApplyBalance(so, new Vector2(4.4f, 6.4f), new Vector2(2.4f, 3.1f), new Vector2Int(1, 3));

    private static GameObject[] WeightedEnemies(params (GameObject prefab, int weight)[] entries)
    {
        List<GameObject> list = new List<GameObject>();
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i].prefab == null) continue;
            for (int w = 0; w < entries[i].weight; w++) list.Add(entries[i].prefab);
        }
        return list.ToArray();
    }

    // Ghi bậc quái + danh sách dự phòng (gộp mọi quái của khu); drop table khu để trống để mỗi quái rơi theo bảng riêng.
    private static void WriteEnemyTiers(SerializedObject so, params (int fromFloor, GameObject[] prefabs)[] tiers)
    {
        SerializedProperty prop = so.FindProperty("enemyTiers");
        prop.ClearArray();

        List<GameObject> all = new List<GameObject>();
        for (int i = 0; i < tiers.Length; i++)
        {
            prop.InsertArrayElementAtIndex(i);
            SerializedProperty elem = prop.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("fromFloor").intValue = tiers[i].fromFloor;
            WriteObjectArray(elem.FindPropertyRelative("enemyPrefabs"), tiers[i].prefabs);

            for (int j = 0; j < tiers[i].prefabs.Length; j++)
            {
                if (!all.Contains(tiers[i].prefabs[j])) all.Add(tiers[i].prefabs[j]);
            }
        }

        WriteObjectArray(so.FindProperty("enemyPrefabs"), all.ToArray());
        so.FindProperty("enemyDropTable").objectReferenceValue = null;
    }

    // Earth 1–40: Slime, Sprout, rồi Nấm Rêu & Duggy, cuối khu Goblin Giáo & Big Slime Tím
    private static void ApplyEarthEnemies(SerializedObject so)
    {
        WriteEnemyTiers(so,
            (11, WeightedEnemies((enemies.GreenSlime, 3), (enemies.PinkSprout, 2))),
            (21, WeightedEnemies((enemies.GreenSlime, 2), (enemies.PinkSprout, 2), (enemies.MossyMyconid, 2), (enemies.Duggy, 1))),
            (31, WeightedEnemies((enemies.PinkSprout, 1), (enemies.MossyMyconid, 2), (enemies.Duggy, 2), (enemies.SpearGoblin, 2), (enemies.PurpleSlime, 1))));
    }

    // Ice 41–80: Slime/Sprout Băng, thêm Nấm Băng, cuối khu Big Slime Băng & Goblin Cung
    private static void ApplyIceEnemies(SerializedObject so)
    {
        WriteEnemyTiers(so,
            (41, WeightedEnemies((enemies.FrostSlime, 3), (enemies.FrostSprout, 2))),
            (51, WeightedEnemies((enemies.FrostSlime, 2), (enemies.FrostSprout, 2), (enemies.FrostMyconid, 2))),
            (61, WeightedEnemies((enemies.FrostSprout, 1), (enemies.FrostMyconid, 2), (enemies.BigFrostSlime, 2), (enemies.ArcherGoblin, 2))));
    }

    // Lava 81–120: Nấm Lửa & Slime Bóng Tối, thêm Goblin Bom, rồi Hoa Độc; Slime Vàng hiếm xuyên suốt
    private static void ApplyLavaEnemies(SerializedObject so)
    {
        WriteEnemyTiers(so,
            (81, WeightedEnemies((enemies.EmberMyconid, 3), (enemies.ShadowSlime, 2), (enemies.GoldenSlime, 1))),
            (91, WeightedEnemies((enemies.EmberMyconid, 3), (enemies.ShadowSlime, 2), (enemies.BombGoblin, 2), (enemies.GoldenSlime, 1))),
            (101, WeightedEnemies((enemies.EmberMyconid, 2), (enemies.ShadowSlime, 2), (enemies.BombGoblin, 2), (enemies.VenomBloom, 2), (enemies.GoldenSlime, 1))));
    }

    // Lặp prefab để tạo trọng số xuất hiện (generator chọn ngẫu nhiên đều trong mảng)
    private static Rock[] Weighted(params (Rock rock, int weight)[] entries)
    {
        List<Rock> list = new List<Rock>();
        for (int i = 0; i < entries.Length; i++)
        {
            if (entries[i].rock == null) continue;
            for (int w = 0; w < entries[i].weight; w++) list.Add(entries[i].rock);
        }
        return list.ToArray();
    }

    // Earth 1–40: đồng, đá, than; cuối khu xuất hiện sắt để báo trước Ice
    private static void ApplyEarthOres(SerializedObject so)
    {
        WriteObjectArray(so.FindProperty("rockPrefabs"), LoadBasicRocks());
        so.FindProperty("rockDropTable").objectReferenceValue = ores.BasicRock;
        WriteOreTiers(so,
            Tier(11, Weighted((ores.Copper, 3), (ores.Coal, 1)), null, 2),
            Tier(21, Weighted((ores.Copper, 2), (ores.Coal, 2)), null, 2),
            Tier(31, Weighted((ores.Copper, 2), (ores.Coal, 2), (ores.Iron, 1)), null, 3));
    }

    // Ice 41–80: sắt, than, khoáng vật (tinh thể băng → Frost Ore, Amethyst, Sapphire)
    private static void ApplyIceOres(SerializedObject so)
    {
        WriteObjectArray(so.FindProperty("rockPrefabs"), LoadBasicRocks());
        so.FindProperty("rockDropTable").objectReferenceValue = ores.IceBasicRock;
        WriteOreTiers(so,
            Tier(41, Weighted((ores.Iron, 3), (ores.Coal, 2), (ores.IceCrystal, 1)), null, 3),
            Tier(61, Weighted((ores.Iron, 2), (ores.Coal, 1), (ores.IceCrystal, 2)), null, 4));
    }

    // Lava 81–120: vàng, khoáng vật quý (Ruby → Crimson Ore; Obsidian → Obsidian/Shadow Ore)
    private static void ApplyLavaOres(SerializedObject so)
    {
        WriteObjectArray(so.FindProperty("rockPrefabs"), LoadBasicRocks());
        so.FindProperty("rockDropTable").objectReferenceValue = ores.LavaBasicRock;
        WriteOreTiers(so,
            Tier(81, Weighted((ores.Gold, 3), (ores.Coal, 1), (ores.Ruby, 1)), null, 4),
            Tier(101, Weighted((ores.Gold, 2), (ores.Ruby, 2), (ores.Obsidian, 1)), null, 5));
    }

    private static void SeedEarth(SerializedObject so)
    {
        SeedCommon(so, MineZone.Earth, "Earth Zone", 1, 40);
        so.FindProperty("rockDurabilityStartEnd").vector2IntValue = new Vector2Int(1, 2);
        so.FindProperty("enemyCountBonusStartEnd").vector2IntValue = new Vector2Int(0, 2);
        so.FindProperty("enemyHpMultiplierStartEnd").vector2Value = new Vector2(1.0f, 2.0f);
        so.FindProperty("enemyDamageMultiplierStartEnd").vector2Value = new Vector2(1.0f, 1.6f);
        so.FindProperty("exitChanceStartEnd").vector2Value = new Vector2(0.15f, 0.12f);
        so.FindProperty("guaranteedExitStartEnd").vector2IntValue = new Vector2Int(10, 13);
    }

    private static void SeedIce(SerializedObject so)
    {
        SeedCommon(so, MineZone.Ice, "Ice Zone", 41, 80);
        so.FindProperty("rockDurabilityStartEnd").vector2IntValue = new Vector2Int(2, 3);
        so.FindProperty("enemyCountBonusStartEnd").vector2IntValue = new Vector2Int(1, 3);
        so.FindProperty("enemyHpMultiplierStartEnd").vector2Value = new Vector2(2.2f, 3.6f);
        so.FindProperty("enemyDamageMultiplierStartEnd").vector2Value = new Vector2(1.7f, 2.4f);
        so.FindProperty("exitChanceStartEnd").vector2Value = new Vector2(0.13f, 0.11f);
        so.FindProperty("guaranteedExitStartEnd").vector2IntValue = new Vector2Int(12, 15);
    }

    private static void SeedLava(SerializedObject so)
    {
        SeedCommon(so, MineZone.Lava, "Lava Zone", 81, 120);
        so.FindProperty("rockDurabilityStartEnd").vector2IntValue = new Vector2Int(3, 4);
        so.FindProperty("enemyCountBonusStartEnd").vector2IntValue = new Vector2Int(2, 4);
        so.FindProperty("enemyHpMultiplierStartEnd").vector2Value = new Vector2(3.8f, 6.0f);
        so.FindProperty("enemyDamageMultiplierStartEnd").vector2Value = new Vector2(2.5f, 3.5f);
        so.FindProperty("exitChanceStartEnd").vector2Value = new Vector2(0.12f, 0.10f);
        so.FindProperty("guaranteedExitStartEnd").vector2IntValue = new Vector2Int(13, 16);
    }

    private static void SeedCommon(SerializedObject so, MineZone zone, string displayName, int startFloor, int endFloor)
    {
        so.FindProperty("zone").enumValueIndex = (int)zone;
        so.FindProperty("displayName").stringValue = displayName;
        so.FindProperty("startFloor").intValue = startFloor;
        so.FindProperty("endFloor").intValue = endFloor;

        // Chu kỳ 10 tầng theo nhịp Phase 7 (ô thứ 5 là tầng an toàn)
        MineMapData open = LoadMap("MineMap_OpenChamber");
        MineMapData corridor = LoadMap("MineMap_NarrowCorridor");
        MineMapData branching = LoadMap("MineMap_BranchingPaths");
        MineMapData ore = LoadMap("MineMap_OreChamber");
        MineMapData monster = LoadMap("MineMap_MonsterDen");
        MineMapData reward = LoadMap("MineMap_RewardChamber");
        WriteObjectArray(so.FindProperty("layoutCycle"),
            new[] { open, corridor, open, branching, reward, ore, branching, monster, ore, ore });
        so.FindProperty("safeMap").objectReferenceValue = reward;
        so.FindProperty("safeFloorInterval").intValue = 10;
        so.FindProperty("safeFloorOffset").intValue = 5;

        // Dự phòng ban đầu: 3 quái Phase 4; ApplyXxxEnemies (P4) ghi đè bằng bậc quái riêng của từng khu
        WriteObjectArray(so.FindProperty("enemyPrefabs"), LoadPhase4Enemies());
        so.FindProperty("enemyDropTable").objectReferenceValue = LoadDrop(DropTableMonsterPath);
        so.FindProperty("oreDensityStartEnd").vector2Value = new Vector2(1f, 1.2f);
    }

    #region Theme Seeds (P2)

    private static MineZoneTheme LoadOrSeedTheme(string assetName, Action<SerializedObject> seed)
    {
        string path = $"{ZoneFolder}/{assetName}.asset";
        MineZoneTheme theme = AssetDatabase.LoadAssetAtPath<MineZoneTheme>(path);
        if (theme != null) return theme;

        theme = ScriptableObject.CreateInstance<MineZoneTheme>();
        AssetDatabase.CreateAsset(theme, path);

        SerializedObject so = new SerializedObject(theme);
        seed(so);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(theme);

        Debug.Log($"[MinePhase8Builder] Đã tạo giao diện khu vực '{path}' với giá trị gợi ý.");
        return theme;
    }

    // Gán theme cho khu vực chưa có (khu vực tạo ở lần chạy P1 trước đó chưa có field theme).
    private static void EnsureZoneTheme(MineZoneData zone, MineZoneTheme theme)
    {
        if (zone == null || theme == null || zone.Theme != null) return;

        SerializedObject so = new SerializedObject(zone);
        so.FindProperty("theme").objectReferenceValue = theme;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(zone);
    }

    // Earth: giữ nguyên tile hang nâu, rải pha lê đồng (cam) và than (đen), ánh sáng mặc định của scene
    private static void SeedEarthTheme(SerializedObject so)
    {
        so.FindProperty("floorTint").colorValue = Color.white;
        so.FindProperty("wallTint").colorValue = Color.white;
        WriteObjectArray(so.FindProperty("decorSprites"),
            Concat(LoadCaveCrystals(CrystalOrangeStart), LoadCaveCrystals(CrystalBlackStart)));
        so.FindProperty("decorDensity").floatValue = 0.18f;
        so.FindProperty("overrideGlobalLight").boolValue = false;
    }

    // Ice: sàn tuyết, tường ám xanh lạnh, pha lê trắng/xanh, ánh sáng xanh băng
    private static void SeedIceTheme(SerializedObject so)
    {
        Sprite snow = LoadSprite(WinterSheetPath, SnowFloorSpriteName);
        WriteObjectArray(so.FindProperty("floorSpriteOverrides"), snow != null ? new[] { snow } : Array.Empty<Sprite>());
        so.FindProperty("floorTint").colorValue = new Color(0.78f, 0.88f, 1f, 1f);
        so.FindProperty("wallTint").colorValue = new Color(0.72f, 0.84f, 1f, 1f);
        WriteObjectArray(so.FindProperty("decorSprites"),
            Concat(LoadCaveCrystals(CrystalWhiteStart), LoadCaveCrystals(CrystalBlueStart)));
        so.FindProperty("decorDensity").floatValue = 0.25f;
        so.FindProperty("overrideGlobalLight").boolValue = true;
        so.FindProperty("lightColor").colorValue = new Color(0.72f, 0.84f, 1f, 1f);
        so.FindProperty("lightIntensity").floatValue = 0.8f;
    }

    // Lava: sàn & tường ám đỏ cam, pha lê đỏ/vàng, ánh sáng cam dung nham
    private static void SeedLavaTheme(SerializedObject so)
    {
        so.FindProperty("floorTint").colorValue = new Color(1f, 0.72f, 0.6f, 1f);
        so.FindProperty("wallTint").colorValue = new Color(1f, 0.62f, 0.5f, 1f);
        WriteObjectArray(so.FindProperty("decorSprites"),
            Concat(LoadCaveCrystals(CrystalRedStart), LoadCaveCrystals(CrystalGoldStart)));
        so.FindProperty("decorDensity").floatValue = 0.25f;
        so.FindProperty("overrideGlobalLight").boolValue = true;
        so.FindProperty("lightColor").colorValue = new Color(1f, 0.68f, 0.5f, 1f);
        so.FindProperty("lightIntensity").floatValue = 0.9f;
    }

    private static Sprite[] LoadCaveCrystals(int startIndex)
    {
        List<Sprite> list = new List<Sprite>();
        for (int i = 0; i < CrystalTilesPerColor; i++)
        {
            Sprite s = LoadSprite(CavesSheetPath, $"Caves_{startIndex + i}");
            if (s != null) list.Add(s);
        }
        return list.ToArray();
    }

    private static readonly Dictionary<string, Dictionary<string, Sprite>> SpriteSheetCache = new Dictionary<string, Dictionary<string, Sprite>>();

    private static Sprite LoadSprite(string sheetPath, string spriteName)
    {
        if (!SpriteSheetCache.TryGetValue(sheetPath, out Dictionary<string, Sprite> sheet))
        {
            sheet = new Dictionary<string, Sprite>();
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite s) sheet[s.name] = s;
            }
            SpriteSheetCache[sheetPath] = sheet;
        }

        if (sheet.TryGetValue(spriteName, out Sprite sprite)) return sprite;
        Debug.LogWarning($"[MinePhase8Builder] Không tìm thấy sprite '{spriteName}' trong '{sheetPath}'.");
        return null;
    }

    private static Sprite[] Concat(Sprite[] a, Sprite[] b)
    {
        Sprite[] result = new Sprite[a.Length + b.Length];
        a.CopyTo(result, 0);
        b.CopyTo(result, a.Length);
        return result;
    }

    #endregion

    private static MineZoneOreTier Tier(int fromFloor, Rock[] ores, DropTable drop, int durability)
    {
        List<Rock> valid = new List<Rock>();
        for (int i = 0; i < ores.Length; i++) if (ores[i] != null) valid.Add(ores[i]);

        return new MineZoneOreTier
        {
            fromFloor = fromFloor,
            orePrefabs = valid.ToArray(),
            oreDropTable = drop,
            oreDurability = durability
        };
    }

    private static void WriteOreTiers(SerializedObject so, params MineZoneOreTier[] tiers)
    {
        SerializedProperty prop = so.FindProperty("oreTiers");
        prop.ClearArray();
        for (int i = 0; i < tiers.Length; i++)
        {
            prop.InsertArrayElementAtIndex(i);
            SerializedProperty elem = prop.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("fromFloor").intValue = tiers[i].fromFloor;
            WriteObjectArray(elem.FindPropertyRelative("orePrefabs"), tiers[i].orePrefabs);
            elem.FindPropertyRelative("oreDropTable").objectReferenceValue = tiers[i].oreDropTable;
            elem.FindPropertyRelative("oreDurability").intValue = tiers[i].oreDurability;
        }
    }

    #endregion

    #region Helpers

    private static MineMapData LoadMap(string assetName)
    {
        MineMapData map = AssetDatabase.LoadAssetAtPath<MineMapData>($"{MapDataFolder}/{assetName}.asset");
        if (map == null) Debug.LogWarning($"[MinePhase8Builder] Không tìm thấy MineMapData '{assetName}'.");
        return map;
    }

    private static Rock LoadRock(string prefabPath)
    {
        GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        return go != null ? go.GetComponent<Rock>() : null;
    }

    private static DropTable LoadDrop(string path)
    {
        return AssetDatabase.LoadAssetAtPath<DropTable>(path);
    }

    private static Rock[] LoadBasicRocks()
    {
        List<Rock> list = new List<Rock>();
        for (int i = 0; i < BasicRockPrefabPaths.Length; i++)
        {
            Rock rock = LoadRock(BasicRockPrefabPaths[i]);
            if (rock != null) list.Add(rock);
        }
        return list.ToArray();
    }

    private static GameObject[] LoadPhase4Enemies()
    {
        string[] paths =
        {
            MinePhase4Builder.GreenSlimePrefabPath,
            MinePhase4Builder.PurpleSlimePrefabPath,
            MinePhase4Builder.SpearGoblinPrefabPath
        };

        List<GameObject> list = new List<GameObject>();
        for (int i = 0; i < paths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
            if (go != null) list.Add(go);
        }
        return list.ToArray();
    }

    private static void WriteObjectArray<T>(SerializedProperty arrayProp, T[] items) where T : UnityEngine.Object
    {
        arrayProp.ClearArray();
        if (items == null) return;
        for (int i = 0; i < items.Length; i++)
        {
            arrayProp.InsertArrayElementAtIndex(i);
            arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = items[i];
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string folderName = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }
        AssetDatabase.CreateFolder(parent, folderName);
    }

    #endregion
}
