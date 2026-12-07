using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

// Công cụ Editor dựng trọn bộ nội dung Phase 7 – Content Expansion:
// - Bảo toàn 100% MineMap_OpenChamber.prefab nếu bạn đã tùy biến Tilemap
// - Sinh 5 Map Layout Prefab còn lại (tất cả >= 26x18 tiles để khớp CameraFollow nguyên bản):
//   NarrowCorridor (30x20), BranchingPaths (32x22), OreChamber (30x22), MonsterDen (30x22), RewardChamber (26x18)
// - Sinh đủ 6 MineMapData SO và 10 MineFloorData SO cân bằng vào MineFloorDatabase.asset
// - Công cụ Stress Validation chạy 10 lượt ngẫu nhiên x 10 tầng = 100 lượt kiểm tra BFS & CameraBounds
public static class MinePhase7Builder
{
    private const string FloorTileAssetPath = "Assets/Tiles/Mining/MineFloorTile.asset";
    private const string WallTileAssetPath = "Assets/Tiles/Mining/MineWallTile.asset";
    private const string MineDoorSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/Mine/Door Mine.png";

    private const string MapsPrefabFolder = "Assets/Prefabs/Mining/Maps";
    private const string MapDataFolder = "Assets/Data/Mining/Maps";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";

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

    private struct MapBuildSpec
    {
        public string PrefabName;
        public string MapId;
        public string DisplayName;
        public MineMapLayoutType LayoutType;
        public int MinX, MaxX, MinY, MaxY;
        public float SafeZoneRadius;
        public int RecMinRocks, RecMaxRocks;
        public Func<int, int, bool> IsWallCell;
        public Vector3Int EntryCell;
        public Vector3Int ReturnDoorCell;
        public Vector3Int[] ExitCells;
        public Vector3Int[] RockCells;
        public Vector3Int[] OreCells;
        public Vector3Int[] EnemyCells;
        public Vector3Int? RewardChestCell;
    }

    [MenuItem("Tools/Mining/Build Phase 7 Content (6 Maps + 10 Floors)")]
    public static void BuildPhase7Content()
    {
        EnsureFolder(MapsPrefabFolder);
        EnsureFolder(MapDataFolder);
        EnsureFolder(FloorDataFolder);

        Tile floorTile = AssetDatabase.LoadAssetAtPath<Tile>(FloorTileAssetPath);
        Tile wallTile = AssetDatabase.LoadAssetAtPath<Tile>(WallTileAssetPath);
        Sprite doorSprite = LoadSpriteFromSheet(MineDoorSheetPath, "Door Mine_0", 0);

        if (floorTile == null || wallTile == null)
        {
            Debug.LogError("[MinePhase7Builder] Chưa có MineFloorTile / MineWallTile. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước!");
            return;
        }

        // 1. Bảo toàn MineMap_OpenChamber.prefab đã có
        MineMapInstance openChamberPrefab = AssetDatabase.LoadAssetAtPath<MineMapInstance>(MapsPrefabFolder + "/MineMap_OpenChamber.prefab");
        if (openChamberPrefab == null)
        {
            Debug.LogWarning("[MinePhase7Builder] Chưa tìm thấy MineMap_OpenChamber.prefab. Đang chạy Phase 1 Builder trước...");
            MinePhase1Builder.BuildPhase1Assets();
            openChamberPrefab = AssetDatabase.LoadAssetAtPath<MineMapInstance>(MapsPrefabFolder + "/MineMap_OpenChamber.prefab");
        }
        MineMapData mapOpen = CreateOrUpdateMapData("MineMap_OpenChamber", "open_chamber", "Open Chamber", MineMapLayoutType.OpenChamber, openChamberPrefab, 2.5f, 6, 16);

        // 2. Xây dựng 5 Map Layout Prefab còn lại (>= 26x18 tiles tương thích CameraFollow)
        MineMapData mapCorridor = BuildLayoutAndData(CreateNarrowCorridorSpec(), floorTile, wallTile, doorSprite);
        MineMapData mapBranching = BuildLayoutAndData(CreateBranchingPathsSpec(), floorTile, wallTile, doorSprite);
        MineMapData mapOre = BuildLayoutAndData(CreateOreChamberSpec(), floorTile, wallTile, doorSprite);
        MineMapData mapMonster = BuildLayoutAndData(CreateMonsterDenSpec(), floorTile, wallTile, doorSprite);
        MineMapData mapReward = BuildLayoutAndData(CreateRewardChamberSpec(), floorTile, wallTile, doorSprite);

        // 3. Tải tài nguyên Rock/Ore/DropTables & phần thưởng Tầng 10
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

        // 4. Tạo cấu hình cân bằng đủ 10 tầng
        List<MineFloorData> allFloors = new List<MineFloorData>
        {
            ConfigureFloor(1, MineFloorType.Normal, mapOpen, new Vector2Int(8, 10), new Vector2Int(1, 2), Vector2Int.zero,
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.25f, 5, isElevator: true, hasReward: false, null),

            ConfigureFloor(2, MineFloorType.Normal, mapCorridor, new Vector2Int(8, 11), new Vector2Int(3, 5), Vector2Int.zero,
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.22f, 6, isElevator: false, hasReward: false, null),

            ConfigureFloor(3, MineFloorType.Normal, mapOpen, new Vector2Int(8, 11), new Vector2Int(2, 4), new Vector2Int(1, 2),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.20f, 6, isElevator: false, hasReward: false, null),

            ConfigureFloor(4, MineFloorType.Normal, mapBranching, new Vector2Int(10, 13), new Vector2Int(4, 6), new Vector2Int(2, 3),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.18f, 7, isElevator: false, hasReward: false, null),

            ConfigureFloor(5, MineFloorType.Safe, mapReward, Vector2Int.zero, Vector2Int.zero, Vector2Int.zero,
                Array.Empty<Rock>(), null, 1, Array.Empty<Rock>(), null, 1, null,
                MineExitConditionType.Immediate, 1f, 1, isElevator: true, hasReward: false, null),

            ConfigureFloor(6, MineFloorType.Normal, mapOre, new Vector2Int(8, 11), new Vector2Int(6, 9), new Vector2Int(2, 3),
                basicRocks, basicDrop, 1, copperOnly, copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.18f, 7, isElevator: false, hasReward: false, null),

            ConfigureFloor(7, MineFloorType.Normal, mapBranching, new Vector2Int(10, 14), new Vector2Int(5, 8), new Vector2Int(3, 4),
                basicRocks, basicDrop, 1, copperAndIron, ironDrop != null ? ironDrop : copperDrop, 2, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.16f, 8, isElevator: false, hasReward: false, null),

            ConfigureFloor(8, MineFloorType.ClearEnemies, mapMonster, new Vector2Int(5, 8), new Vector2Int(2, 4), new Vector2Int(4, 5),
                basicRocks, basicDrop, 1, ironOnly, ironDrop != null ? ironDrop : copperDrop, 3, monsterDrop,
                MineExitConditionType.ClearAllEnemies, 0f, 1, isElevator: false, hasReward: false, null),

            ConfigureFloor(9, MineFloorType.Normal, mapOre, new Vector2Int(10, 14), new Vector2Int(7, 10), new Vector2Int(3, 5),
                basicRocks, basicDrop, 1, ironOnly, ironDrop != null ? ironDrop : copperDrop, 3, monsterDrop,
                MineExitConditionType.BreakRocksChance, 0.15f, 8, isElevator: false, hasReward: false, null),

            ConfigureFloor(10, MineFloorType.Reward, mapReward, Vector2Int.zero, Vector2Int.zero, Vector2Int.zero,
                Array.Empty<Rock>(), null, 1, Array.Empty<Rock>(), null, 1, null,
                MineExitConditionType.Immediate, 0f, 1, isElevator: false, hasReward: true, floor10Rewards)
        };

        // 5. Cập nhật MineFloorDatabase.asset đầy đủ 10 tầng
        SaveFloorDatabase(allFloors, new[] { 1, 5 });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 6. Chạy Stress Validation 100 lượt
        RunFull10FloorStressValidation();

        Debug.Log("<color=green>[MinePhase7Builder]</color> Đã dựng xong 6 Map Layout & cấu hình đủ 10 tầng trong MineFloorDatabase!");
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
                for (int r = 0; r < runsPerFloor; r++)
                {
                    totalRuns++;
                    MineSpawnPlan plan = BuildRandomizedTestPlan(temp, floor.MapData, floor);
                    MineMapValidationResult result = MineMapValidator.Validate(temp, floor.MapData, floor, plan);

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
                }

                Debug.Log($"[MineStressValidator] Tầng {floor.FloorNumber:00} ({floor.MapData.MapId}, {floor.FloorType}): {floorPass}/{runsPerFloor} PASS.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(temp.gameObject);
            }
        }

        string color = failRuns == 0 ? "green" : "red";
        Debug.Log($"<color={color}>[MineStressValidator]</color> TỔNG KẾT: {passRuns}/{totalRuns} PASS, {failRuns} FAIL.");
    }

    #region 5 New Map Layout Specs (>= 26x18)

    private static MapBuildSpec CreateNarrowCorridorSpec()
    {
        return new MapBuildSpec
        {
            PrefabName = "MineMap_NarrowCorridor",
            MapId = "narrow_corridor",
            DisplayName = "Narrow Corridor",
            LayoutType = MineMapLayoutType.NarrowCorridor,
            MinX = -15, MaxX = 14, MinY = -10, MaxY = 9, // 30x20
            SafeZoneRadius = 2.5f,
            RecMinRocks = 8, RecMaxRocks = 18,
            IsWallCell = (x, y) =>
            {
                // Hành lang chữ S rộng 4 tiles + 2 hốc quặng
                bool topHall = y >= 4 && y <= 7 && x >= -12 && x <= 11;
                bool rightBend = x >= 8 && x <= 11 && y >= -2 && y <= 7;
                bool midHall = y >= -2 && y <= 1 && x >= -12 && x <= 11;
                bool leftBend = x >= -12 && x <= -9 && y >= -7 && y <= 1;
                bool botHall = y >= -7 && y <= -4 && x >= -12 && x <= 11;
                bool alcoveTop = x >= -2 && x <= 2 && y >= 2 && y <= 4;
                bool alcoveBot = x >= -2 && x <= 2 && y >= -4 && y <= -2;
                return !(topHall || rightBend || midHall || leftBend || botHall || alcoveTop || alcoveBot);
            },
            EntryCell = new Vector3Int(-11, 6, 0),
            ReturnDoorCell = new Vector3Int(-11, 7, 0),
            ExitCells = new[]
            {
                new Vector3Int(10, -5, 0),
                new Vector3Int(10, -6, 0),
                new Vector3Int(5, -6, 0)
            },
            RockCells = new[]
            {
                new Vector3Int(-8, 6, 0), new Vector3Int(-5, 5, 0), new Vector3Int(-1, 6, 0),
                new Vector3Int(3, 5, 0), new Vector3Int(6, 6, 0), new Vector3Int(9, 4, 0),
                new Vector3Int(9, 2, 0), new Vector3Int(6, 0, 0), new Vector3Int(3, -1, 0),
                new Vector3Int(-1, 0, 0), new Vector3Int(-4, -1, 0), new Vector3Int(-7, 0, 0),
                new Vector3Int(-10, -2, 0), new Vector3Int(-10, -4, 0), new Vector3Int(-7, -5, 0),
                new Vector3Int(-3, -6, 0), new Vector3Int(1, -5, 0), new Vector3Int(7, -6, 0)
            },
            OreCells = new[]
            {
                new Vector3Int(-2, 3, 0), new Vector3Int(0, 3, 0), new Vector3Int(2, 3, 0),
                new Vector3Int(10, 5, 0),
                new Vector3Int(-2, -3, 0), new Vector3Int(0, -3, 0), new Vector3Int(2, -3, 0),
                new Vector3Int(8, -5, 0)
            },
            EnemyCells = new[]
            {
                new Vector3Int(4, 6, 0),
                new Vector3Int(9, 0, 0),
                new Vector3Int(-5, 0, 0),
                new Vector3Int(-5, -6, 0),
                new Vector3Int(4, -5, 0)
            }
        };
    }

    private static MapBuildSpec CreateBranchingPathsSpec()
    {
        return new MapBuildSpec
        {
            PrefabName = "MineMap_BranchingPaths",
            MapId = "branching_paths",
            DisplayName = "Branching Paths",
            LayoutType = MineMapLayoutType.BranchingPaths,
            MinX = -16, MaxX = 15, MinY = -11, MaxY = 10, // 32x22
            SafeZoneRadius = 2.5f,
            RecMinRocks = 10, RecMaxRocks = 22,
            IsWallCell = (x, y) =>
            {
                bool border = x <= -14 || x >= 13 || y <= -9 || y >= 8;
                bool centerDivider = x >= -3 && x <= 3 && y >= -3 && y <= 3;
                bool leftPillar = (x == -9 && y == 0);
                bool rightPillar = (x == 9 && y == 0);
                return border || centerDivider || leftPillar || rightPillar;
            },
            EntryCell = new Vector3Int(0, -6, 0),
            ReturnDoorCell = new Vector3Int(0, -8, 0),
            ExitCells = new[]
            {
                new Vector3Int(0, 6, 0),
                new Vector3Int(9, 6, 0),
                new Vector3Int(-9, 6, 0),
                new Vector3Int(10, 2, 0)
            },
            RockCells = new[]
            {
                // Nhánh trái (nhiều đá + quặng)
                new Vector3Int(-12, -5, 0), new Vector3Int(-9, -6, 0), new Vector3Int(-6, -5, 0),
                new Vector3Int(-11, -2, 0), new Vector3Int(-7, -2, 0), new Vector3Int(-5, -1, 0),
                new Vector3Int(-11, 2, 0), new Vector3Int(-7, 2, 0), new Vector3Int(-5, 3, 0),
                new Vector3Int(-11, 5, 0), new Vector3Int(-6, 5, 0),
                // Nhánh phải (nhanh hơn hướng tới Exit)
                new Vector3Int(6, -5, 0), new Vector3Int(9, -6, 0), new Vector3Int(11, -4, 0),
                new Vector3Int(6, -2, 0), new Vector3Int(11, -1, 0), new Vector3Int(6, 2, 0),
                new Vector3Int(11, 4, 0), new Vector3Int(6, 5, 0),
                // Sảnh hội tụ phía trên
                new Vector3Int(-3, 6, 0), new Vector3Int(3, 6, 0), new Vector3Int(0, 5, 0)
            },
            OreCells = new[]
            {
                new Vector3Int(-12, -1, 0), new Vector3Int(-12, 1, 0), new Vector3Int(-12, 3, 0),
                new Vector3Int(-8, 3, 0), new Vector3Int(-8, -3, 0), new Vector3Int(-6, 1, 0),
                new Vector3Int(-12, 6, 0),
                new Vector3Int(11, -6, 0), new Vector3Int(11, 1, 0), new Vector3Int(11, 6, 0)
            },
            EnemyCells = new[]
            {
                new Vector3Int(-8, -1, 0),
                new Vector3Int(-10, 4, 0),
                new Vector3Int(-2, 5, 0),
                new Vector3Int(2, 5, 0),
                new Vector3Int(8, -1, 0),
                new Vector3Int(8, 4, 0)
            }
        };
    }

    private static MapBuildSpec CreateOreChamberSpec()
    {
        return new MapBuildSpec
        {
            PrefabName = "MineMap_OreChamber",
            MapId = "ore_chamber",
            DisplayName = "Ore Chamber",
            LayoutType = MineMapLayoutType.OreChamber,
            MinX = -15, MaxX = 14, MinY = -11, MaxY = 10, // 30x22
            SafeZoneRadius = 2.5f,
            RecMinRocks = 8, RecMaxRocks = 18,
            IsWallCell = (x, y) =>
            {
                bool centerHall = x >= -8 && x <= 8 && y >= -6 && y <= 6;
                bool nwAlcove = x >= -12 && x <= -7 && y >= 3 && y <= 7;
                bool neAlcove = x >= 7 && x <= 11 && y >= 3 && y <= 7;
                bool swAlcove = x >= -12 && x <= -7 && y >= -8 && y <= -3;
                bool seAlcove = x >= 7 && x <= 11 && y >= -8 && y <= -3;
                bool topEntryPocket = x >= -2 && x <= 2 && y >= 6 && y <= 7;
                bool walkable = centerHall || nwAlcove || neAlcove || swAlcove || seAlcove || topEntryPocket;

                bool pillar = (x == -5 && y == 2) || (x == 5 && y == 2) || (x == -5 && y == -3) || (x == 5 && y == -3);
                return !walkable || pillar;
            },
            EntryCell = new Vector3Int(0, 6, 0),
            ReturnDoorCell = new Vector3Int(0, 7, 0),
            ExitCells = new[]
            {
                new Vector3Int(0, -5, 0),
                new Vector3Int(-6, -1, 0),
                new Vector3Int(6, -1, 0)
            },
            RockCells = new[]
            {
                new Vector3Int(-6, 5, 0), new Vector3Int(-3, 5, 0), new Vector3Int(3, 5, 0), new Vector3Int(6, 5, 0),
                new Vector3Int(-7, 1, 0), new Vector3Int(-3, 2, 0), new Vector3Int(3, 2, 0), new Vector3Int(7, 1, 0),
                new Vector3Int(-3, 0, 0), new Vector3Int(0, 0, 0), new Vector3Int(3, 0, 0),
                new Vector3Int(-7, -2, 0), new Vector3Int(7, -2, 0),
                new Vector3Int(-3, -4, 0), new Vector3Int(3, -4, 0),
                new Vector3Int(-6, -5, 0), new Vector3Int(6, -5, 0), new Vector3Int(0, -3, 0)
            },
            OreCells = new[]
            {
                // Hốc Tây-Bắc
                new Vector3Int(-11, 6, 0), new Vector3Int(-9, 6, 0), new Vector3Int(-11, 4, 0), new Vector3Int(-9, 4, 0),
                // Hốc Đông-Bắc
                new Vector3Int(9, 6, 0), new Vector3Int(10, 5, 0), new Vector3Int(9, 4, 0),
                // Hốc Tây-Nam
                new Vector3Int(-11, -4, 0), new Vector3Int(-11, -7, 0), new Vector3Int(-9, -7, 0), new Vector3Int(-8, -5, 0),
                // Hốc Đông-Nam
                new Vector3Int(9, -4, 0), new Vector3Int(10, -7, 0), new Vector3Int(8, -7, 0)
            },
            EnemyCells = new[]
            {
                new Vector3Int(-4, 0, 0),
                new Vector3Int(4, 0, 0),
                new Vector3Int(-2, -3, 0),
                new Vector3Int(2, -3, 0),
                new Vector3Int(-8, 5, 0),
                new Vector3Int(8, -5, 0)
            }
        };
    }

    private static MapBuildSpec CreateMonsterDenSpec()
    {
        return new MapBuildSpec
        {
            PrefabName = "MineMap_MonsterDen",
            MapId = "monster_den",
            DisplayName = "Monster Den",
            LayoutType = MineMapLayoutType.MonsterDen,
            MinX = -15, MaxX = 14, MinY = -11, MaxY = 10, // 30x22
            SafeZoneRadius = 3.5f,
            RecMinRocks = 5, RecMaxRocks = 12,
            IsWallCell = (x, y) =>
            {
                bool border = x <= -13 || x >= 12 || y <= -9 || y >= 8;
                bool pillar = (x == -8 && y == 3) || (x == 8 && y == 3) || (x == -8 && y == -4) || (x == 8 && y == -4);
                return border || pillar;
            },
            EntryCell = new Vector3Int(0, 6, 0),
            ReturnDoorCell = new Vector3Int(0, 7, 0),
            ExitCells = new[]
            {
                new Vector3Int(0, -1, 0),
                new Vector3Int(0, -6, 0)
            },
            RockCells = new[]
            {
                new Vector3Int(-10, 5, 0), new Vector3Int(-6, 5, 0), new Vector3Int(6, 5, 0), new Vector3Int(10, 5, 0),
                new Vector3Int(-11, 0, 0), new Vector3Int(11, 0, 0),
                new Vector3Int(-10, -6, 0), new Vector3Int(-5, -7, 0), new Vector3Int(5, -7, 0), new Vector3Int(10, -6, 0),
                new Vector3Int(-5, 1, 0), new Vector3Int(5, 1, 0)
            },
            OreCells = new[]
            {
                new Vector3Int(-11, 3, 0), new Vector3Int(11, 3, 0),
                new Vector3Int(-11, -3, 0), new Vector3Int(11, -3, 0),
                new Vector3Int(-4, -5, 0), new Vector3Int(4, -5, 0)
            },
            EnemyCells = new[]
            {
                new Vector3Int(-6, -1, 0), new Vector3Int(-2, -1, 0), new Vector3Int(2, -1, 0), new Vector3Int(6, -1, 0),
                new Vector3Int(-6, -5, 0), new Vector3Int(-2, -5, 0), new Vector3Int(2, -5, 0), new Vector3Int(6, -5, 0)
            }
        };
    }

    private static MapBuildSpec CreateRewardChamberSpec()
    {
        return new MapBuildSpec
        {
            PrefabName = "MineMap_RewardChamber",
            MapId = "reward_chamber",
            DisplayName = "Reward Chamber",
            LayoutType = MineMapLayoutType.RewardChamber,
            MinX = -13, MaxX = 12, MinY = -9, MaxY = 8, // 26x18 (đủ lớn cho CameraFollow, lòng phòng gọn ở tâm)
            SafeZoneRadius = 2.5f,
            RecMinRocks = 0, RecMaxRocks = 0,
            IsWallCell = (x, y) =>
            {
                bool innerSanctuary = x >= -6 && x <= 5 && y >= -4 && y <= 4;
                return !innerSanctuary;
            },
            EntryCell = new Vector3Int(0, 3, 0),
            ReturnDoorCell = new Vector3Int(0, 4, 0),
            ExitCells = new[]
            {
                new Vector3Int(0, -3, 0)
            },
            RockCells = Array.Empty<Vector3Int>(),
            OreCells = Array.Empty<Vector3Int>(),
            EnemyCells = Array.Empty<Vector3Int>(),
            RewardChestCell = new Vector3Int(0, 0, 0)
        };
    }

    #endregion

    #region Helpers

    private static MineMapData BuildLayoutAndData(MapBuildSpec spec, Tile floorTile, Tile wallTile, Sprite doorSprite)
    {
        string prefabPath = $"{MapsPrefabFolder}/{spec.PrefabName}.prefab";
        MineMapInstance prefab = BuildMapPrefab(spec, prefabPath, floorTile, wallTile, doorSprite);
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
        Tile floorTile,
        Tile wallTile,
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
                    floorTilemap.SetTile(cell, floorTile);
                    if (spec.IsWallCell(x, y))
                    {
                        wallTilemap.SetTile(cell, wallTile);
                    }
                }
            }

            // CameraBounds
            GameObject boundsGo = new GameObject("CameraBounds");
            boundsGo.transform.SetParent(root.transform, false);

            Transform clampMin = new GameObject("ClampMin").transform;
            clampMin.SetParent(boundsGo.transform, false);
            clampMin.position = new Vector3(spec.MinX, spec.MinY, 0f);

            Transform clampMax = new GameObject("ClampMax").transform;
            clampMax.SetParent(boundsGo.transform, false);
            clampMax.position = new Vector3(spec.MaxX + 1, spec.MaxY + 1, 0f);

            // StaticProps -> MineReturnDoor
            GameObject propsGo = new GameObject("StaticProps");
            propsGo.transform.SetParent(root.transform, false);

            GameObject doorGo = new GameObject("MineReturnDoor");
            doorGo.transform.SetParent(propsGo.transform, false);
            doorGo.layer = InteractableLayer;
            doorGo.transform.position = floorTilemap.GetCellCenterWorld(spec.ReturnDoorCell);

            SpriteRenderer doorSr = doorGo.AddComponent<SpriteRenderer>();
            doorSr.sprite = doorSprite;
            doorSr.sortingOrder = 0;

            BoxCollider2D doorCol = doorGo.AddComponent<BoxCollider2D>();
            doorCol.size = new Vector2(1.2f, 1.2f);
            doorCol.isTrigger = true;
            MineReturnDoor returnDoor = doorGo.AddComponent<MineReturnDoor>();

            // SpawnPoints
            GameObject spRoot = new GameObject("SpawnPoints");
            spRoot.transform.SetParent(root.transform, false);

            CreateSpawnPoint(spRoot.transform, floorTilemap, "EntryPoint", spec.EntryCell, MineSpawnPointType.Entry, required: true, safeZonePreview: spec.SafeZoneRadius);
            CreateSpawnGroup(spRoot.transform, floorTilemap, "ExitCandidates", spec.ExitCells, MineSpawnPointType.Exit);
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

        HashSet<Vector3Int> entryBuffer = new HashSet<Vector3Int> { plan.EntryCell, plan.EntryCell + Vector3Int.down };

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
        List<Vector3Int> pool = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        for (int i = 0; i < points.Count; i++)
        {
            Vector3Int cell = map.WorldToCell(points[i].transform.position);
            if (!map.IsStructurallyWalkable(cell) || reserved.Contains(cell) || avoid.Contains(cell) || !seen.Add(cell)) continue;
            pool.Add(cell);
        }

        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int count = Mathf.Min(targetCount, pool.Count);
        for (int i = 0; i < count; i++)
        {
            reserved.Add(pool[i]);
            output.Add(pool[i]);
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
        List<Vector3Int> pool = new List<Vector3Int>();
        HashSet<Vector3Int> seen = new HashSet<Vector3Int>();

        for (int i = 0; i < points.Count; i++)
        {
            Vector3Int cell = map.WorldToCell(points[i].transform.position);
            if (!map.IsStructurallyWalkable(cell) || reserved.Contains(cell) || !seen.Add(cell)) continue;
            if (Vector2.Distance(entryWorld, map.GetCellCenterWorld(cell)) <= safeRadius) continue;
            pool.Add(cell);
        }

        for (int i = pool.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (pool[i], pool[j]) = (pool[j], pool[i]);
        }

        int count = Mathf.Min(targetCount, pool.Count);
        for (int i = 0; i < count; i++)
        {
            reserved.Add(pool[i]);
            output.Add(pool[i]);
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

    private static void CreateSpawnGroup(Transform parent, Tilemap floorTilemap, string groupName, Vector3Int[] cells, MineSpawnPointType type)
    {
        if (cells == null || cells.Length == 0) return;

        GameObject groupGo = new GameObject(groupName);
        groupGo.transform.SetParent(parent, false);
        for (int i = 0; i < cells.Length; i++)
        {
            CreateSpawnPoint(groupGo.transform, floorTilemap, $"{type}_{i + 1:00}", cells[i], type);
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
