using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

// Công cụ Editor dựng trọn bộ nội dung Phase 7 – Cave Map Expansion (6 Maps + 10 Floors):
// - Dựng đầy đủ 6 Map Layout Prefab dạng hang động mở rộng (30x22 -> 48x34 tiles) với:
//   + Hành lang hẹp 2–3 ô, nhiều nhánh rẽ & vòng lặp kết nối (loops)
//   + Chốt chặn đá/quặng/quái giữa đường gắn cờ isRequired = true
//   + Bảo toàn tông Floor Tile riêng (Cave_Floor_128x128_Tiles_16x16_*) của từng bản đồ
// - Đồng bộ 6 MineMapData SO và 10 MineFloorData SO cân bằng vào MineFloorDatabase.asset
// - Công cụ Stress Validation chạy 10 lượt ngẫu nhiên x 10 tầng = 100 lượt kiểm tra BFS, isRequired & CameraBounds
public static class MinePhase7Builder
{
    private const string FloorTileAssetPath = "Assets/Tiles/Mining/MineFloorTile.asset";
    private const string WallTileAssetPath = "Assets/Tiles/Mining/MineWallTile.asset";
    private const string MineDoorSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/Mine/Door Mine.png";

    private const string CaveFloorTile47Path = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Cave_Floor_128x128_Tiles_16x16_47.asset";
    private const string CaveFloorTile15Path = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Cave_Floor_128x128_Tiles_16x16_15.asset";
    private const string CaveFloorTile61Path = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Cave_Floor_128x128_Tiles_16x16_61.asset";
    private const string CaveFloorTile63Path = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Cave_Floor_128x128_Tiles_16x16_63.asset";
    private const string CaveFloorTile31Path = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Cave_Floor_128x128_Tiles_16x16_31.asset";

    private const string MapsPrefabFolder = "Assets/Prefabs/Mining/Maps";
    private const string MapDataFolder = "Assets/Data/Mining/Maps";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";
    private const string MineExitLadderOutPrefabPath = "Assets/Prefabs/Mining/Props/MineExitLadderOut.prefab";

    private const string CopperOrePrefabPath = "Assets/Prefabs/Mining/Rocks/MineOre_Copper.prefab";
    private const string IronOrePrefabPath = "Assets/Prefabs/Mining/Rocks/MineOre_Iron.prefab";
    private const string DropTableBasicPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Basic.asset";
    private const string DropTableCopperPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Copper.asset";
    private const string DropTableIronPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Iron.asset";
    private const string DropTableMonsterPath = "Assets/Data/DropTables/Foraging/DropTable_Monster_Common.asset";

    private const string RewardCopperPickaxePath = "Assets/Data/InventoryItem/Tool/Copper Pickaxe.asset";
    private const string RewardDiamondPath = "Assets/Data/InventoryItem/Resource/Diamond.asset";
    private const string RewardCoalPath = "Assets/Data/InventoryItem/Resource/Coal.asset";

    private static readonly string[] ExistingRockPrefabPaths =
    {
        "Assets/Prefabs/Rock/Ground stones.prefab",
        "Assets/Prefabs/Rock/Ground stones_1.prefab",
        "Assets/Prefabs/Rock/Ground stones_2.prefab",
        "Assets/Prefabs/Rock/Ground stones_3.prefab"
    };

    private const int InteractableLayer = 8;

    private struct SpawnCellSpec
    {
        public Vector3Int Cell;
        public bool IsRequired;
    }

    private struct MapBuildSpec
    {
        public string PrefabName;
        public string MapId;
        public string DisplayName;
        public MineMapLayoutType LayoutType;
        public string CustomFloorTilePath;
        public int MinX, MaxX, MinY, MaxY;
        public float SafeZoneRadius;
        public int RecMinRocks, RecMaxRocks;
        public HashSet<Vector3Int> WallCells;
        public Vector3Int EntryCell;
        public Vector3Int ReturnDoorCell;
        public Vector3Int[] ExitCells;
        public SpawnCellSpec[] RockCells;
        public SpawnCellSpec[] OreCells;
        public SpawnCellSpec[] EnemyCells;
        public Vector3Int? RewardChestCell;
    }

    [MenuItem("Tools/Mining/Build Phase 7 Content (6 Maps + 10 Floors)")]
    public static void BuildPhase7Content()
    {
        EnsureFolder(MapsPrefabFolder);
        EnsureFolder(MapDataFolder);
        EnsureFolder(FloorDataFolder);

        TileBase fallbackFloorTile = AssetDatabase.LoadAssetAtPath<TileBase>(FloorTileAssetPath);
        TileBase wallTile = AssetDatabase.LoadAssetAtPath<TileBase>(WallTileAssetPath);
        Sprite doorSprite = LoadSpriteFromSheet(MineDoorSheetPath, "Door Mine_0", 0);

        if (fallbackFloorTile == null || wallTile == null)
        {
            Debug.LogError("[MinePhase7Builder] Chưa có MineFloorTile / MineWallTile. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước!");
            return;
        }

        // 1. Xây dựng lại cả 6 Map Layout Prefab hang động mở rộng & bảo toàn tông Floor Tile riêng
        MineMapData mapOpen = BuildLayoutAndData(CreateOpenChamberSpec(), fallbackFloorTile, wallTile, doorSprite);
        MineMapData mapCorridor = BuildLayoutAndData(CreateNarrowCorridorSpec(), fallbackFloorTile, wallTile, doorSprite);
        MineMapData mapBranching = BuildLayoutAndData(CreateBranchingPathsSpec(), fallbackFloorTile, wallTile, doorSprite);
        MineMapData mapOre = BuildLayoutAndData(CreateOreChamberSpec(), fallbackFloorTile, wallTile, doorSprite);
        MineMapData mapMonster = BuildLayoutAndData(CreateMonsterDenSpec(), fallbackFloorTile, wallTile, doorSprite);
        MineMapData mapReward = BuildLayoutAndData(CreateRewardChamberSpec(), fallbackFloorTile, wallTile, doorSprite);

        // 2. Tải tài nguyên Rock/Ore/DropTables & phần thưởng Tầng 10
        Rock[] basicRocks = LoadBasicRockPrefabs();
        Rock copperOre = AssetDatabase.LoadAssetAtPath<GameObject>(CopperOrePrefabPath)?.GetComponent<Rock>();
        Rock ironOre = AssetDatabase.LoadAssetAtPath<GameObject>(IronOrePrefabPath)?.GetComponent<Rock>();

        DropTable basicDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableBasicPath);
        DropTable copperDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableCopperPath);
        DropTable ironDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableIronPath);
        DropTable monsterDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableMonsterPath);

        Rock[] copperOnly = copperOre != null ? new[] { copperOre } : Array.Empty<Rock>();
        Rock[] ironOnly = ironOre != null ? new[] { ironOre } : copperOnly;
        Rock[] copperAndIron = (copperOre != null && ironOre != null) ? new[] { copperOre, ironOre } : copperOnly;

        List<MineRewardEntry> floor10Rewards = BuildFloor10Rewards();

        // 3. Tạo cấu hình cân bằng đủ 10 tầng tương ứng diện tích mở rộng & số chốt chặn isRequired
        List<MineFloorData> allFloors = new List<MineFloorData>
        {
            ConfigureFloor(1, MineFloorType.Normal, mapOpen, new Vector2Int(12, 16), new Vector2Int(2, 4), Vector2Int.zero,
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.20f, 7, isElevator: true, hasReward: false, null),

            ConfigureFloor(2, MineFloorType.Normal, mapCorridor, new Vector2Int(16, 22), new Vector2Int(5, 8), Vector2Int.zero,
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.18f, 8, isElevator: false, hasReward: false, null),

            ConfigureFloor(3, MineFloorType.Normal, mapOpen, new Vector2Int(14, 18), new Vector2Int(4, 6), new Vector2Int(2, 3),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.18f, 8, isElevator: false, hasReward: false, null),

            ConfigureFloor(4, MineFloorType.Normal, mapBranching, new Vector2Int(20, 26), new Vector2Int(6, 10), new Vector2Int(3, 5),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.15f, 10, isElevator: false, hasReward: false, null),

            ConfigureFloor(5, MineFloorType.Safe, mapReward, Vector2Int.zero, Vector2Int.zero, Vector2Int.zero,
                Array.Empty<Rock>(), null, 1, Array.Empty<Rock>(), null, 1, null,
                MineExitConditionType.Immediate, 1f, 1, isElevator: true, hasReward: false, null),

            ConfigureFloor(6, MineFloorType.Normal, mapOre, new Vector2Int(16, 22), new Vector2Int(10, 14), new Vector2Int(3, 5),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.15f, 10, isElevator: false, hasReward: false, null),

            ConfigureFloor(7, MineFloorType.Normal, mapBranching, new Vector2Int(22, 28), new Vector2Int(8, 12), new Vector2Int(4, 6),
                basicRocks, basicDrop, 1, copperAndIron, ironDrop != null ? ironDrop : copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.14f, 11, isElevator: false, hasReward: false, null),

            ConfigureFloor(8, MineFloorType.ClearEnemies, mapMonster, new Vector2Int(12, 16), new Vector2Int(4, 6), new Vector2Int(5, 7),
                basicRocks, basicDrop, 1, ironOnly, ironDrop != null ? ironDrop : copperDrop, 3, monsterDrop,
                MineExitConditionType.ClearAllEnemies, 0f, 1, isElevator: false, hasReward: false, null),

            ConfigureFloor(9, MineFloorType.Normal, mapOre, new Vector2Int(18, 24), new Vector2Int(12, 16), new Vector2Int(5, 7),
                basicRocks, basicDrop, 1, ironOnly, ironDrop != null ? ironDrop : copperDrop, 3, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.13f, 12, isElevator: false, hasReward: false, null),

            ConfigureFloor(10, MineFloorType.Reward, mapReward, Vector2Int.zero, Vector2Int.zero, Vector2Int.zero,
                Array.Empty<Rock>(), null, 1, Array.Empty<Rock>(), null, 1, null,
                MineExitConditionType.Immediate, 0f, 1, isElevator: false, hasReward: true, floor10Rewards)
        };

        // 4. Cập nhật MineFloorDatabase.asset đầy đủ 10 tầng
        SaveFloorDatabase(allFloors, new[] { 1, 5 });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 5. Chạy Stress Validation 100 lượt
        RunFull10FloorStressValidation();

        Debug.Log("<color=green>[MinePhase7Builder]</color> Đã dựng xong 6 Map Hang Động mở rộng & đồng bộ đủ 10 tầng trong MineFloorDatabase!");
    }

    [MenuItem("Tools/Mining/Run Full 10-Floor Stress Validation")]
    public static void RunFull10FloorStressValidation()
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            Debug.LogError($"[MineStressValidator] Không tìm thấy '{FloorDatabasePath}'.");
            return;
        }

        const int runsPerFloor = 10;
        int totalRuns = 0;
        int passRuns = 0;
        int failRuns = 0;
        int warningRuns = 0;

        for (int f = 0; f < db.Floors.Count; f++)
        {
            MineFloorData floor = db.Floors[f];
            if (floor == null || floor.MapData == null || floor.MapData.MapPrefab == null)
            {
                Debug.LogError($"[MineStressValidator] Tầng index {f} bị thiếu cấu hình!");
                failRuns += runsPerFloor;
                totalRuns += runsPerFloor;
                continue;
            }

            MineMapInstance temp = UnityEngine.Object.Instantiate(floor.MapData.MapPrefab, Vector3.zero, Quaternion.identity);
            temp.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                temp.CollectSpawnPoints();

                // Kiểm tra biên CameraFollow >= 24 x 14
                if (temp.CameraClampMin != null && temp.CameraClampMax != null)
                {
                    float width = temp.CameraClampMax.position.x - temp.CameraClampMin.position.x;
                    float height = temp.CameraClampMax.position.y - temp.CameraClampMin.position.y;
                    if (width < 24f || height < 14f)
                    {
                        Debug.LogWarning($"[MineStressValidator] Tầng {floor.FloorNumber} ({floor.MapData.MapId}) có CameraBounds nhỏ ({width:0.#}x{height:0.#} < 24x14).");
                    }
                }

                int floorPass = 0;
                int floorWarnings = 0;
                int lastReachable = 0;
                for (int r = 0; r < runsPerFloor; r++)
                {
                    totalRuns++;
                    MineSpawnPlan plan = BuildRandomizedTestPlan(temp, floor.MapData, floor);
                    MineMapValidationResult result = MineMapValidator.Validate(temp, floor.MapData, floor, plan);
                    lastReachable = result.ReachableCells.Count;

                    if (result.IsValid)
                    {
                        passRuns++;
                        floorPass++;
                    }
                    else
                    {
                        failRuns++;
                        Debug.LogError($"[MineStressValidator] FAIL Tầng {floor.FloorNumber} ({floor.MapData.MapId}) lượt {r + 1}: {string.Join(" | ", result.Errors)}");
                    }

                    if (result.Warnings.Count > 0)
                    {
                        floorWarnings++;
                        warningRuns++;
                        if (r == 0)
                        {
                            Debug.LogWarning($"[MineStressValidator] WARN Tầng {floor.FloorNumber} ({floor.MapData.MapId}): {string.Join(" | ", result.Warnings)}");
                        }
                    }
                }

                Debug.Log($"[MineStressValidator] Tầng {floor.FloorNumber:00} ({floor.MapData.MapId}, {floor.FloorType}): {floorPass}/{runsPerFloor} PASS, {floorWarnings} WARN | Walkable={lastReachable}, Points(R:{temp.RockPoints.Count}, O:{temp.OrePoints.Count}, E:{temp.EnemyPoints.Count}, X:{temp.ExitPoints.Count}).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp.gameObject);
            }
        }

        string color = failRuns == 0 ? "green" : "red";
        Debug.Log($"<color={color}>[MineStressValidator]</color> TỔNG KẾT: {passRuns}/{totalRuns} PASS, {failRuns} FAIL, {warningRuns} WARN.");
    }

    #region 6 Expanded Cave Map Layout Specs (ASCII Grid)
    // Ký hiệu ASCII:
    //   '#' = Tường hang (WallTilemap + FloorTilemap)
    //   '.' = Sàn hang đi được (FloorTilemap)
    //   'E' = EntryPoint (isRequired = true)
    //   'D' = MineReturnDoor
    //   'X' = ExitCandidate
    //   'R' = Chốt đá bắt buộc (Rock, isRequired = true)
    //   'r' = Điểm đá ngẫu nhiên (Rock, isRequired = false)
    //   'O' = Chốt quặng bắt buộc (Ore, isRequired = true)
    //   'o' = Điểm quặng ngẫu nhiên (Ore, isRequired = false)
    //   'M' = Quái canh chốt bắt buộc (Enemy, isRequired = true)
    //   'm' = Điểm quái ngẫu nhiên (Enemy, isRequired = false)
    //   'C' = RewardChestPoint (isRequired = true)

    private static MapBuildSpec CreateOpenChamberSpec()
    {
        // 38x28: Khoang trung tâm chia trụ đá + 2 hành lang hông + đường nối ngang + 3 chốt đá/quặng kín lối
        string[] rows =
        {
            "######################################",
            "######################################",
            "##################D###################",
            "################..E..#################",
            "##############.........###############",
            "####......###....r....###......#######",
            "###..o..r....r.......r....r..o..######",
            "###..r...#####.......#####...r..######",
            "#####..#######..###..#######..########",
            "#####RR#######..###..#######RO########",
            "###......####..r...r..####......######",
            "####..r..###...r...r...###..r...######",
            "####.....####..m...m..####......######",
            "####..o..#####.......#####..o...######",
            "####.....#######...#######......######",
            "#####..r.#######RRR#######.r..########",
            "###o.....#######...#######.....o..####",
            "###..o...#####...M...#####...O....####",
            "###..r...####.........####...r..r.####",
            "####.....r...r.......r...r........####",
            "#####..r.###....m.m....###..r...######",
            "######.......r.......r.......r..######",
            "#######..r....###.###....r..o...######",
            "#######..X.......X.......X......######",
            "########......r..M..r.......X...######",
            "##########..o....r....o..#############",
            "######################################",
            "######################################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_OpenChamber",
            mapId: "open_chamber",
            displayName: "Open Chamber",
            layoutType: MineMapLayoutType.OpenChamber,
            customFloorTilePath: CaveFloorTile47Path,
            safeZoneRadius: 3.0f,
            recMinRocks: 12,
            recMaxRocks: 24,
            rows: rows);
    }

    private static MapBuildSpec CreateNarrowCorridorSpec()
    {
        // 44x30: Đường hầm chữ S hẹp 2–3 ô + 2 đường tắt dọc bị đá/quặng bịt kín + 3 hốc quặng thụt sâu
        string[] rows =
        {
            "############################################",
            "############################################",
            "#####D######################################",
            "####.E..####################################",
            "####....r.....r.....r......r..........######",
            "####......r....r....r.....m.....r..o..######",
            "###########..#############..#####..#########",
            "###########RR#############RO#####RR#########",
            "###########..###..o..#####..#####..#########",
            "###########..###.o.O.#####..#####.....######",
            "########.....###..R..#####..#####..r..######",
            "#######..r..........r.............m...######",
            "#######...r..m..r.......r....r....r...######",
            "#######..################..#################",
            "#######RR################RO#################",
            "#######..################..#################",
            "#######..###..o..###..r..##..###############",
            "#######..###.r.O.###..m..##..###############",
            "#######..###..R..###..r..##..#####...o..####",
            "#######.....r.......r.....r........r..o.####",
            "#######..r....m...r....M....r...r.......####",
            "#########..r....######..######..###..#######",
            "############..########RR######..###RO#######",
            "######.o......########..######..###..#######",
            "######...r..r.....r.........r......X....####",
            "######..o.....M..r...r..m..r...r..o..X..####",
            "########....X........r.......X..........####",
            "############################################",
            "############################################",
            "############################################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_NarrowCorridor",
            mapId: "narrow_corridor",
            displayName: "Narrow Corridor",
            layoutType: MineMapLayoutType.NarrowCorridor,
            customFloorTilePath: CaveFloorTile47Path,
            safeZoneRadius: 3.0f,
            recMinRocks: 16,
            recMaxRocks: 28,
            rows: rows);
    }

    private static MapBuildSpec CreateBranchingPathsSpec()
    {
        // 48x34: Entry phía Nam -> 3 nhánh hang hẹp (Tây giàu quặng / Giữa phục kích / Đông đường vòng) + 2 hành lang ngang -> Sảnh Bắc
        string[] rows =
        {
            "################################################",
            "################################################",
            "##############..o......X......o..###############",
            "##########..X....r...#####...r....X..###########",
            "#######..r....m......#####......m....r..########",
            "######..o..r....r......X......r....r..o..#######",
            "######......######..r..X..r..######......#######",
            "########..########....m......########..#########",
            "########RR########..#####....########RO#########",
            "###o....##..#####...##RR#.....#####..##....o.###",
            "###..O..##..#####..###..###...#####..##..O...###",
            "###..r......####...###..###....####......r...###",
            "######..r...r...m..###..###..m...r...r...#######",
            "######..#######....###..###....#######...#######",
            "######..#######..r..........r..#######...#######",
            "#####...#######.....r..m..r....#######....######",
            "####..r.#######..#####..#####..#######.r..######",
            "####..M.#######..#####RR#####..#######.M..######",
            "####....#######..#####..#####..#######....######",
            "####.r..###..o...####.r..####...o..###..r.######",
            "####....###..O..r....r..r....r..o..###....######",
            "#####..####..r...####....####..r...####...######",
            "#####..##############.m..##############..#######",
            "#####RR##############....##############RO#######",
            "#####..###############r..################..#####",
            "#####..r..############M..##############..r.#####",
            "######....r..r...#####RR#####.....r..r.....#####",
            "#######..o......r............r......o...########",
            "##########..r......r......r......r..############",
            "################............####################",
            "#####################.E..#######################",
            "#####################.D..#######################",
            "################################################",
            "################################################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_BranchingPaths",
            mapId: "branching_paths",
            displayName: "Branching Paths",
            layoutType: MineMapLayoutType.BranchingPaths,
            customFloorTilePath: CaveFloorTile15Path,
            safeZoneRadius: 3.0f,
            recMinRocks: 20,
            recMaxRocks: 32,
            rows: rows);
    }

    private static MapBuildSpec CreateOreChamberSpec()
    {
        // 46x32: Hệ thống hầm lò tỏa ra 6 hốc khoáng sản sâu + hành lang vòng ngoài nối các hốc, bị chặn bởi chốt đá/quặng & quái canh
        string[] rows =
        {
            "##############################################",
            "##############################################",
            "######################D#######################",
            "###################...E...####################",
            "###..o.o..#########.......#########..o.o..####",
            "###..o....#####..r....r....r..#####....o..####",
            "###...r...RO...r...r.....r...r...OR...r...####",
            "####..######..#######...#######..######..#####",
            "####RR######..#######.r.#######..######RR#####",
            "####..######..###..r.m.m.r..###..######..#####",
            "####..######..###..#######..###..######..#####",
            "####..######..###..#######..###..######..#####",
            "###o..r...RR..###..M.###.M..###..RR...r..o.###",
            "###..o.O..##..###..r.###.r..###..##..O.o...###",
            "###..r....##..###..#######..###..##....r...###",
            "####..######..###..###X###..###..######..#####",
            "####..######..####.m.r.r.m.####..######..#####",
            "####..######..#######...#######..######..#####",
            "####RO######..#######RRR#######..######OR#####",
            "####..######..####...###...####..######..#####",
            "###o......####..r.....M.....r..####......o.###",
            "###..o....r...r.m..r..r..r..m.r...r....o...###",
            "###..o.r..####..####.....####..####..r.o...###",
            "####......####..####.r.r.####..####......#####",
            "#####..r..#####......X.X......#####..r..######",
            "#######..o..r....m.........m....r..o..########",
            "##########..r....r....X....r....r..###########",
            "##############..o....r....o..#################",
            "##############################################",
            "##############################################",
            "##############################################",
            "##############################################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_OreChamber",
            mapId: "ore_chamber",
            displayName: "Ore Chamber",
            layoutType: MineMapLayoutType.OreChamber,
            customFloorTilePath: CaveFloorTile61Path,
            safeZoneRadius: 3.0f,
            recMinRocks: 16,
            recMaxRocks: 28,
            rows: rows);
    }

    private static MapBuildSpec CreateMonsterDenSpec()
    {
        // 46x32: Hang ổ quái 4 khoang (Tây / Giữa / Đông / Nam) nối bằng hầm 3 ô có chốt đá chặn cửa từng khoang
        string[] rows =
        {
            "##############################################",
            "##############################################",
            "######################D#######################",
            "###################...E...####################",
            "###############...............################",
            "###########.....r...........r.....############",
            "#####.....r..#######.....#######..r.....######",
            "####...o.....#######..r..#######.....o..######",
            "####..###############RRR################..####",
            "####..###############...################..####",
            "####RR##############.....###############RR####",
            "###...r......###..###...###..###......r...####",
            "###..o.m.....###..###.M.###..###.....m.o..####",
            "###....M.....r........r........r.....M....####",
            "###..r.......###......X......###.......r..####",
            "###.......m..###..###...###..###..m.......####",
            "####..r......###..###.M.###..###......r..#####",
            "####..######..####...r.r...####..######..#####",
            "####..######..######.....######..######..#####",
            "####RO######..######..r..######..######OR#####",
            "####..r..r..########..R..########..r..r..#####",
            "#####........#######.....#######.........#####",
            "######..m...r....m....r....m....r...m...######",
            "#######..o......####.....####......o...#######",
            "#########...r...####..M..####...r...##########",
            "###########.....r...X...X...r.....############",
            "#############..o....r...r....o..##############",
            "##############################################",
            "##############################################",
            "##############################################",
            "##############################################",
            "##############################################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_MonsterDen",
            mapId: "monster_den",
            displayName: "Monster Den",
            layoutType: MineMapLayoutType.MonsterDen,
            customFloorTilePath: CaveFloorTile63Path,
            safeZoneRadius: 4.0f,
            recMinRocks: 12,
            recMaxRocks: 20,
            rows: rows);
    }

    private static MapBuildSpec CreateRewardChamberSpec()
    {
        // 30x22: Hành lang đá hẹp 3 ô dẫn vào thánh địa hang động hình bát giác chứa Rương thưởng & Lối xuống
        string[] rows =
        {
            "##############################",
            "##############################",
            "##############D###############",
            "#############.E.##############",
            "#############...##############",
            "#############...##############",
            "#############...##############",
            "###########.......############",
            "#########...........##########",
            "#######...............########",
            "######..##.........##..#######",
            "######........C........#######",
            "######..##.........##..#######",
            "#######...............########",
            "#########...........##########",
            "###########...X...############",
            "############.....#############",
            "##############################",
            "##############################",
            "##############################",
            "##############################",
            "##############################"
        };

        return BuildSpecFromAscii(
            prefabName: "MineMap_RewardChamber",
            mapId: "reward_chamber",
            displayName: "Reward Chamber",
            layoutType: MineMapLayoutType.RewardChamber,
            customFloorTilePath: CaveFloorTile31Path,
            safeZoneRadius: 2.5f,
            recMinRocks: 0,
            recMaxRocks: 0,
            rows: rows);
    }

    private static MapBuildSpec BuildSpecFromAscii(
        string prefabName,
        string mapId,
        string displayName,
        MineMapLayoutType layoutType,
        string customFloorTilePath,
        float safeZoneRadius,
        int recMinRocks,
        int recMaxRocks,
        string[] rows)
    {
        int height = rows.Length;
        int width = rows[0].Length;
        int minX = -(width / 2);
        int maxX = minX + width - 1;
        int minY = -(height / 2);
        int maxY = minY + height - 1;

        HashSet<Vector3Int> walls = new HashSet<Vector3Int>();
        Vector3Int entry = Vector3Int.zero;
        Vector3Int returnDoor = Vector3Int.up;
        List<Vector3Int> exits = new List<Vector3Int>();
        List<SpawnCellSpec> rocks = new List<SpawnCellSpec>();
        List<SpawnCellSpec> ores = new List<SpawnCellSpec>();
        List<SpawnCellSpec> enemies = new List<SpawnCellSpec>();
        Vector3Int? chest = null;

        for (int rowIdx = 0; rowIdx < height; rowIdx++)
        {
            string line = rows[rowIdx];
            if (line.Length != width)
            {
                Debug.LogError($"[MinePhase7Builder] Map '{prefabName}' hàng {rowIdx} sai độ dài ({line.Length} != {width}).");
                continue;
            }

            // Hàng 0 tương ứng đỉnh trên (maxY), hàng cuối tương ứng đáy dưới (minY)
            int y = maxY - rowIdx;
            for (int colIdx = 0; colIdx < width; colIdx++)
            {
                int x = minX + colIdx;
                Vector3Int cell = new Vector3Int(x, y, 0);
                char ch = line[colIdx];

                switch (ch)
                {
                    case '#':
                        walls.Add(cell);
                        break;
                    case '.':
                        break;
                    case 'E':
                        entry = cell;
                        break;
                    case 'D':
                        returnDoor = cell;
                        break;
                    case 'X':
                        exits.Add(cell);
                        break;
                    case 'R':
                        rocks.Add(new SpawnCellSpec { Cell = cell, IsRequired = true });
                        break;
                    case 'r':
                        rocks.Add(new SpawnCellSpec { Cell = cell, IsRequired = false });
                        break;
                    case 'O':
                        ores.Add(new SpawnCellSpec { Cell = cell, IsRequired = true });
                        break;
                    case 'o':
                        ores.Add(new SpawnCellSpec { Cell = cell, IsRequired = false });
                        break;
                    case 'M':
                        enemies.Add(new SpawnCellSpec { Cell = cell, IsRequired = true });
                        break;
                    case 'm':
                        enemies.Add(new SpawnCellSpec { Cell = cell, IsRequired = false });
                        break;
                    case 'C':
                        chest = cell;
                        break;
                }
            }
        }

        return new MapBuildSpec
        {
            PrefabName = prefabName,
            MapId = mapId,
            DisplayName = displayName,
            LayoutType = layoutType,
            CustomFloorTilePath = customFloorTilePath,
            MinX = minX,
            MaxX = maxX,
            MinY = minY,
            MaxY = maxY,
            SafeZoneRadius = safeZoneRadius,
            RecMinRocks = recMinRocks,
            RecMaxRocks = recMaxRocks,
            WallCells = walls,
            EntryCell = entry,
            ReturnDoorCell = returnDoor,
            ExitCells = exits.ToArray(),
            RockCells = rocks.ToArray(),
            OreCells = ores.ToArray(),
            EnemyCells = enemies.ToArray(),
            RewardChestCell = chest
        };
    }

    #endregion

    #region Helpers

    private static MineMapData BuildLayoutAndData(MapBuildSpec spec, TileBase fallbackFloorTile, TileBase wallTile, Sprite doorSprite)
    {
        string prefabPath = $"{MapsPrefabFolder}/{spec.PrefabName}.prefab";
        TileBase walkableFloorTile = null;
        if (!string.IsNullOrEmpty(spec.CustomFloorTilePath))
        {
            walkableFloorTile = AssetDatabase.LoadAssetAtPath<TileBase>(spec.CustomFloorTilePath);
        }
        if (walkableFloorTile == null)
        {
            walkableFloorTile = fallbackFloorTile;
        }

        MineMapInstance prefab = BuildMapPrefab(spec, prefabPath, walkableFloorTile, fallbackFloorTile, wallTile, doorSprite);
        return CreateOrUpdateMapData(
            spec.PrefabName,
            spec.MapId,
            spec.DisplayName,
            spec.LayoutType,
            prefab,
            spec.SafeZoneRadius,
            spec.RecMinRocks,
            spec.RecMaxRocks);
    }

    private static MineMapInstance BuildMapPrefab(
        MapBuildSpec spec,
        string prefabPath,
        TileBase walkableFloorTile,
        TileBase underWallFloorTile,
        TileBase wallTile,
        Sprite doorSprite)
    {
        GameObject root = new GameObject(spec.PrefabName);
        try
        {
            MineMapInstance mapInstance = root.AddComponent<MineMapInstance>();

            GameObject gridGo = new GameObject("Grid");
            gridGo.transform.SetParent(root.transform, false);
            Grid grid = gridGo.AddComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            GameObject floorGo = new GameObject("FloorTilemap");
            floorGo.transform.SetParent(gridGo.transform, false);
            Tilemap floorTilemap = floorGo.AddComponent<Tilemap>();
            floorGo.AddComponent<TilemapRenderer>().sortingOrder = -10;

            GameObject decorGo = new GameObject("DecorTilemap");
            decorGo.transform.SetParent(gridGo.transform, false);
            decorGo.AddComponent<Tilemap>();
            decorGo.AddComponent<TilemapRenderer>().sortingOrder = -5;

            GameObject wallGo = new GameObject("WallTilemap");
            wallGo.transform.SetParent(gridGo.transform, false);
            Tilemap wallTilemap = wallGo.AddComponent<Tilemap>();
            wallGo.AddComponent<TilemapRenderer>().sortingOrder = -2;

            Rigidbody2D wallRb = wallGo.AddComponent<Rigidbody2D>();
            wallRb.bodyType = RigidbodyType2D.Static;
            TilemapCollider2D wallTileCollider = wallGo.AddComponent<TilemapCollider2D>();
            wallTileCollider.compositeOperation = Collider2D.CompositeOperation.Merge;
            CompositeCollider2D wallComposite = wallGo.AddComponent<CompositeCollider2D>();
            wallComposite.geometryType = CompositeCollider2D.GeometryType.Polygons;

            for (int y = spec.MinY; y <= spec.MaxY; y++)
            {
                for (int x = spec.MinX; x <= spec.MaxX; x++)
                {
                    Vector3Int cell = new Vector3Int(x, y, 0);
                    bool isWall = spec.WallCells != null && spec.WallCells.Contains(cell);
                    floorTilemap.SetTile(cell, isWall ? underWallFloorTile : walkableFloorTile);
                    if (isWall)
                    {
                        wallTilemap.SetTile(cell, wallTile);
                    }
                }
            }

            // CameraBounds khớp đúng kích thước Tilemap
            GameObject boundsGo = new GameObject("CameraBounds");
            boundsGo.transform.SetParent(root.transform, false);

            Transform clampMin = new GameObject("ClampMin").transform;
            clampMin.SetParent(boundsGo.transform, false);
            clampMin.position = new Vector3(spec.MinX, spec.MinY, 0f);

            Transform clampMax = new GameObject("ClampMax").transform;
            clampMax.SetParent(boundsGo.transform, false);
            clampMax.position = new Vector3(spec.MaxX + 1, spec.MaxY + 1, 0f);

            // StaticProps -> MineExitLadderOut (đáy Stairs_4 đặt đúng ô ReturnDoorCell)
            GameObject propsGo = new GameObject("StaticProps");
            propsGo.transform.SetParent(root.transform, false);

            Vector3 returnDoorWorldPos = floorTilemap.GetCellCenterWorld(spec.ReturnDoorCell);
            MineReturnDoor returnDoor = CreateReturnDoorInstance(propsGo.transform, returnDoorWorldPos, doorSprite);

            // SpawnPoints
            GameObject spRoot = new GameObject("SpawnPoints");
            spRoot.transform.SetParent(root.transform, false);

            CreateSpawnPoint(spRoot.transform, floorTilemap, "EntryPoint", spec.EntryCell, MineSpawnPointType.Entry, required: true, safeZonePreview: spec.SafeZoneRadius);
            CreateExitGroup(spRoot.transform, floorTilemap, "ExitCandidates", spec.ExitCells);
            CreateSpawnGroup(spRoot.transform, floorTilemap, "RockPoints", spec.RockCells, MineSpawnPointType.Rock);
            CreateSpawnGroup(spRoot.transform, floorTilemap, "OrePoints", spec.OreCells, MineSpawnPointType.Ore);
            CreateSpawnGroup(spRoot.transform, floorTilemap, "EnemyPoints", spec.EnemyCells, MineSpawnPointType.Enemy);

            if (spec.RewardChestCell.HasValue)
            {
                CreateSpawnPoint(spRoot.transform, floorTilemap, "RewardChestPoint", spec.RewardChestCell.Value, MineSpawnPointType.RewardChest, required: true);
            }

            mapInstance.ConfigureReferences(grid, floorTilemap, wallTilemap, clampMin, clampMax, returnDoor);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return saved.GetComponent<MineMapInstance>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static MineReturnDoor CreateReturnDoorInstance(Transform parent, Vector3 worldPosition, Sprite fallbackDoorSprite)
    {
        GameObject exitLadderOutPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MineExitLadderOutPrefabPath);
        if (exitLadderOutPrefab != null && exitLadderOutPrefab.GetComponent<MineReturnDoor>() != null)
        {
            GameObject ladderInstance = PrefabUtility.InstantiatePrefab(exitLadderOutPrefab, parent) as GameObject;
            if (ladderInstance != null)
            {
                ladderInstance.transform.position = worldPosition;
                return ladderInstance.GetComponent<MineReturnDoor>();
            }
        }

        GameObject doorGo = new GameObject("MineReturnDoor");
        doorGo.transform.SetParent(parent, false);
        doorGo.layer = InteractableLayer;
        doorGo.transform.position = worldPosition;

        SpriteRenderer doorSr = doorGo.AddComponent<SpriteRenderer>();
        doorSr.sprite = fallbackDoorSprite;
        doorSr.sortingOrder = 0;

        BoxCollider2D doorCol = doorGo.AddComponent<BoxCollider2D>();
        doorCol.size = new Vector2(1.2f, 1.2f);
        doorCol.isTrigger = true;
        return doorGo.AddComponent<MineReturnDoor>();
    }

    private static MineMapData CreateOrUpdateMapData(
        string assetName,
        string mapId,
        string displayName,
        MineMapLayoutType layoutType,
        MineMapInstance prefab,
        float safeZoneRadius,
        int recMinRocks,
        int recMaxRocks)
    {
        string path = $"{MapDataFolder}/{assetName}.asset";
        MineMapData data = AssetDatabase.LoadAssetAtPath<MineMapData>(path);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<MineMapData>();
            AssetDatabase.CreateAsset(data, path);
        }

        SerializedObject so = new SerializedObject(data);
        so.FindProperty("mapId").stringValue = mapId;
        so.FindProperty("displayName").stringValue = displayName;
        so.FindProperty("layoutType").enumValueIndex = (int)layoutType;
        so.FindProperty("mapPrefab").objectReferenceValue = prefab;
        so.FindProperty("safeZoneRadius").floatValue = safeZoneRadius;
        so.FindProperty("recommendedMinRocks").intValue = recMinRocks;
        so.FindProperty("recommendedMaxRocks").intValue = recMaxRocks;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);

        return data;
    }

    private static MineFloorData ConfigureFloor(
        int floorNumber,
        MineFloorType floorType,
        MineMapData mapData,
        Vector2Int rockRange,
        Vector2Int oreRange,
        Vector2Int enemyRange,
        Rock[] rockPrefabs,
        DropTable rockDropTable,
        int rockDurability,
        Rock[] orePrefabs,
        DropTable oreDropTable,
        int oreDurability,
        DropTable enemyDropTable,
        MineExitConditionType exitCondition,
        float exitChance,
        int guaranteedRocks,
        bool isElevator,
        bool hasReward,
        List<MineRewardEntry> fixedRewards)
    {
        string path = $"{FloorDataFolder}/MineFloor_{floorNumber:00}.asset";
        MineFloorData floor = AssetDatabase.LoadAssetAtPath<MineFloorData>(path);
        if (floor == null)
        {
            floor = ScriptableObject.CreateInstance<MineFloorData>();
            AssetDatabase.CreateAsset(floor, path);
        }

        SerializedObject so = new SerializedObject(floor);
        so.FindProperty("floorNumber").intValue = floorNumber;
        so.FindProperty("floorType").enumValueIndex = (int)floorType;
        so.FindProperty("mapData").objectReferenceValue = mapData;
        so.FindProperty("rockCountRange").vector2IntValue = rockRange;
        so.FindProperty("oreCountRange").vector2IntValue = oreRange;
        so.FindProperty("enemyCountRange").vector2IntValue = enemyRange;

        WriteObjectArray(so.FindProperty("rockPrefabs"), rockPrefabs);
        so.FindProperty("rockDropTable").objectReferenceValue = rockDropTable;
        so.FindProperty("rockDurability").intValue = Mathf.Max(1, rockDurability);

        WriteObjectArray(so.FindProperty("orePrefabs"), orePrefabs);
        so.FindProperty("oreDropTable").objectReferenceValue = oreDropTable;
        so.FindProperty("oreDurability").intValue = Mathf.Max(1, oreDurability);

        so.FindProperty("enemyDropTable").objectReferenceValue = enemyDropTable;

        // Tự động gắn hoặc bảo toàn enemyPrefabs của Phase 4 nếu các Prefab đã được tạo
        SerializedProperty enemyPrefabsProp = so.FindProperty("enemyPrefabs");
        if (enemyRange.y > 0 && enemyPrefabsProp.arraySize == 0)
        {
            GameObject[] defaultEnemies = ResolvePhase4EnemiesForFloor(floorNumber);
            WriteObjectArray(enemyPrefabsProp, defaultEnemies);
        }

        so.FindProperty("exitCondition").enumValueIndex = (int)exitCondition;
        so.FindProperty("exitChancePerRock").floatValue = exitChance;
        so.FindProperty("guaranteedExitAfterRocksBroken").intValue = Mathf.Max(1, guaranteedRocks);
        so.FindProperty("isElevatorCheckpoint").boolValue = isElevator;
        so.FindProperty("hasRewardChest").boolValue = hasReward;

        SerializedProperty rewardsProp = so.FindProperty("fixedRewards");
        rewardsProp.ClearArray();
        if (fixedRewards != null)
        {
            for (int i = 0; i < fixedRewards.Count; i++)
            {
                rewardsProp.InsertArrayElementAtIndex(i);
                SerializedProperty elem = rewardsProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("item").objectReferenceValue = fixedRewards[i].item;
                elem.FindPropertyRelative("amount").intValue = Mathf.Max(1, fixedRewards[i].amount);
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor);
        return floor;
    }

    private static void SaveFloorDatabase(List<MineFloorData> floors, int[] elevatorMilestones)
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<MineFloorDatabase>();
            AssetDatabase.CreateAsset(db, FloorDatabasePath);
        }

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
        for (int i = 0; i < elevatorMilestones.Length; i++)
        {
            elvProp.InsertArrayElementAtIndex(i);
            elvProp.GetArrayElementAtIndex(i).intValue = elevatorMilestones[i];
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(db);
    }

    private static List<MineRewardEntry> BuildFloor10Rewards()
    {
        List<MineRewardEntry> rewards = new List<MineRewardEntry>();

        ItemData copperPickaxe = AssetDatabase.LoadAssetAtPath<ItemData>(RewardCopperPickaxePath);
        ItemData diamond = AssetDatabase.LoadAssetAtPath<ItemData>(RewardDiamondPath);
        ItemData coal = AssetDatabase.LoadAssetAtPath<ItemData>(RewardCoalPath);

        if (copperPickaxe != null) rewards.Add(new MineRewardEntry { item = copperPickaxe, amount = 1 });
        if (diamond != null) rewards.Add(new MineRewardEntry { item = diamond, amount = 1 });
        if (coal != null) rewards.Add(new MineRewardEntry { item = coal, amount = 10 });

        return rewards;
    }

    private static Rock[] LoadBasicRockPrefabs()
    {
        List<Rock> list = new List<Rock>();
        for (int i = 0; i < ExistingRockPrefabPaths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(ExistingRockPrefabPaths[i]);
            if (go != null && go.TryGetComponent<Rock>(out Rock rock))
            {
                list.Add(rock);
            }
        }
        return list.ToArray();
    }

    private static GameObject[] ResolvePhase4EnemiesForFloor(int floorNumber)
    {
        GameObject green = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.GreenSlimePrefabPath);
        GameObject purple = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.PurpleSlimePrefabPath);
        GameObject goblin = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.SpearGoblinPrefabPath);

        List<GameObject> list = new List<GameObject>();
        switch (floorNumber)
        {
            case 3:
            case 4:
                if (green != null) list.Add(green);
                break;
            case 6:
                if (green != null) list.Add(green);
                if (purple != null) list.Add(purple);
                break;
            case 7:
            case 9:
                if (purple != null) list.Add(purple);
                if (goblin != null) list.Add(goblin);
                break;
            case 8:
                if (green != null) list.Add(green);
                if (purple != null) list.Add(purple);
                if (goblin != null) list.Add(goblin);
                break;
        }
        return list.ToArray();
    }

    private static MineSpawnPlan BuildRandomizedTestPlan(MineMapInstance map, MineMapData mapData, MineFloorData floorData)
    {
        MineSpawnPlan plan = new MineSpawnPlan();
        HashSet<Vector3Int> reserved = new HashSet<Vector3Int>();

        plan.EntryCell = map.EntryPoint != null ? map.WorldToCell(map.EntryPoint.transform.position) : Vector3Int.zero;
        reserved.Add(plan.EntryCell);

        HashSet<Vector3Int> entryBuffer = new HashSet<Vector3Int>
        {
            plan.EntryCell,
            plan.EntryCell + Vector3Int.down,
            plan.EntryCell + Vector3Int.up,
            plan.EntryCell + Vector3Int.left,
            plan.EntryCell + Vector3Int.right
        };

        if (map.ReturnDoor != null)
        {
            Vector3Int doorCell = map.WorldToCell(map.ReturnDoor.transform.position);
            plan.ReturnDoorCell = doorCell;
            if (map.IsStructurallyWalkable(doorCell)) reserved.Add(doorCell);
        }

        for (int i = 0; i < map.ExitPoints.Count; i++)
        {
            Vector3Int cell = map.WorldToCell(map.ExitPoints[i].transform.position);
            if (map.IsStructurallyWalkable(cell) && !plan.CandidateExitCells.Contains(cell))
            {
                plan.CandidateExitCells.Add(cell);
            }
        }

        if (floorData.HasRewardChest && map.RewardChestPoints.Count > 0)
        {
            Vector3Int chestCell = map.WorldToCell(map.RewardChestPoints[0].transform.position);
            if (map.IsStructurallyWalkable(chestCell) && reserved.Add(chestCell))
            {
                plan.PlannedRewardChestCell = chestCell;
            }
        }

        int rocks = UnityEngine.Random.Range(floorData.RockCountRange.x, floorData.RockCountRange.y + 1);
        PickRandom(map, map.RockPoints, rocks, reserved, entryBuffer, plan.PlannedRockCells);

        int ores = UnityEngine.Random.Range(floorData.OreCountRange.x, floorData.OreCountRange.y + 1);
        PickRandom(map, map.OrePoints, ores, reserved, entryBuffer, plan.PlannedOreCells);

        int enemies = UnityEngine.Random.Range(floorData.EnemyCountRange.x, floorData.EnemyCountRange.y + 1);
        PickRandomEnemies(map, map.EnemyPoints, enemies, plan.EntryCell, mapData.SafeZoneRadius, reserved, plan.PlannedEnemyCells);

        return plan;
    }

    private static void PickRandom(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> points,
        int targetCount,
        HashSet<Vector3Int> reserved,
        HashSet<Vector3Int> avoid,
        List<Vector3Int> output)
    {
        if (targetCount <= 0 || points == null) return;
        List<Vector3Int> requiredPool = new List<Vector3Int>();
        List<Vector3Int> optionalPool = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        for (int pass = 0; pass < 2; pass++)
        {
            bool wantRequired = pass == 0;
            for (int i = 0; i < points.Count; i++)
            {
                MineSpawnPoint point = points[i];
                if (point == null || point.IsRequired != wantRequired) continue;

                Vector3Int cell = map.WorldToCell(point.transform.position);
                if (!map.IsStructurallyWalkable(cell) || reserved.Contains(cell) || avoid.Contains(cell) || !seen.Add(cell)) continue;
                if (wantRequired) requiredPool.Add(cell);
                else optionalPool.Add(cell);
            }
        }

        ShuffleCells(requiredPool);
        ShuffleCells(optionalPool);

        int remaining = targetCount;
        int reqCount = Mathf.Min(remaining, requiredPool.Count);
        for (int i = 0; i < reqCount; i++)
        {
            reserved.Add(requiredPool[i]);
            output.Add(requiredPool[i]);
        }
        remaining -= reqCount;

        int optCount = Mathf.Min(remaining, optionalPool.Count);
        for (int i = 0; i < optCount; i++)
        {
            reserved.Add(optionalPool[i]);
            output.Add(optionalPool[i]);
        }
    }

    private static void PickRandomEnemies(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> points,
        int targetCount,
        Vector3Int entryCell,
        float safeRadius,
        HashSet<Vector3Int> reserved,
        List<Vector3Int> output)
    {
        if (targetCount <= 0 || points == null) return;
        Vector3 entryWorld = map.GetCellCenterWorld(entryCell);
        List<Vector3Int> requiredPool = new List<Vector3Int>();
        List<Vector3Int> optionalPool = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        for (int pass = 0; pass < 2; pass++)
        {
            bool wantRequired = pass == 0;
            for (int i = 0; i < points.Count; i++)
            {
                MineSpawnPoint point = points[i];
                if (point == null || point.IsRequired != wantRequired) continue;

                Vector3Int cell = map.WorldToCell(point.transform.position);
                if (!map.IsStructurallyWalkable(cell) || reserved.Contains(cell) || !seen.Add(cell)) continue;
                if (Vector2.Distance(entryWorld, map.GetCellCenterWorld(cell)) <= safeRadius) continue;

                if (wantRequired) requiredPool.Add(cell);
                else optionalPool.Add(cell);
            }
        }

        ShuffleCells(requiredPool);
        ShuffleCells(optionalPool);

        int remaining = targetCount;
        int reqCount = Mathf.Min(remaining, requiredPool.Count);
        for (int i = 0; i < reqCount; i++)
        {
            reserved.Add(requiredPool[i]);
            output.Add(requiredPool[i]);
        }
        remaining -= reqCount;

        int optCount = Mathf.Min(remaining, optionalPool.Count);
        for (int i = 0; i < optCount; i++)
        {
            reserved.Add(optionalPool[i]);
            output.Add(optionalPool[i]);
        }
    }

    private static void ShuffleCells(List<Vector3Int> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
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

    private static void CreateExitGroup(Transform parent, Tilemap floorTilemap, string groupName, Vector3Int[] cells)
    {
        if (cells == null || cells.Length == 0) return;

        GameObject groupGo = new GameObject(groupName);
        groupGo.transform.SetParent(parent, false);
        for (int i = 0; i < cells.Length; i++)
        {
            CreateSpawnPoint(groupGo.transform, floorTilemap, $"Exit_{i + 1:00}", cells[i], MineSpawnPointType.Exit);
        }
    }

    private static void CreateSpawnGroup(Transform parent, Tilemap floorTilemap, string groupName, SpawnCellSpec[] specs, MineSpawnPointType type)
    {
        if (specs == null || specs.Length == 0) return;

        GameObject groupGo = new GameObject(groupName);
        groupGo.transform.SetParent(parent, false);

        int reqIdx = 0;
        int optIdx = 0;
        for (int i = 0; i < specs.Length; i++)
        {
            string objName = specs[i].IsRequired
                ? $"{type}_Choke_{++reqIdx:00}"
                : $"{type}_{++optIdx:00}";
            CreateSpawnPoint(groupGo.transform, floorTilemap, objName, specs[i].Cell, type, required: specs[i].IsRequired);
        }
    }

    private static void CreateSpawnPoint(
        Transform parent,
        Tilemap floorTilemap,
        string name,
        Vector3Int cell,
        MineSpawnPointType type,
        bool required = false,
        float safeZonePreview = 2.5f)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = floorTilemap.GetCellCenterWorld(cell);
        go.AddComponent<MineSpawnPoint>().Configure(type, required, safeZonePreview);
    }

    private static Sprite LoadSpriteFromSheet(string sheetPath, string preferredName, int fallbackIndex)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
        List<Sprite> sprites = new List<Sprite>();
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite s)
            {
                if (s.name == preferredName) return s;
                sprites.Add(s);
            }
        }
        return sprites.Count == 0 ? null : sprites[Mathf.Clamp(fallbackIndex, 0, sprites.Count - 1)];
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
        string folderName = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, folderName);
    }

    #endregion
}
