using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

// Công cụ Editor dựng trọn bộ tài nguyên mẫu Phase 1 cho Mining System – The Mines:
// - Tile sàn/tường hang từ Caves.png
// - Prefab bản đồ mẫu MineMap_OpenChamber.prefab (28x20, Grid 1x1, Wall Collider, SpawnPoints, CameraBounds)
// - Prefab cửa vào MineEntrance.prefab (sẵn sàng kéo thả vào Main.unity)
// - ScriptableObjects: MineMap_OpenChamber, MineFloor_01, MineFloorDatabase
// - Scene Assets/Scenes/Mine.unity (dùng chung CameraFollow từ Main) + đăng ký vào EditorBuildSettings
// - Kiểm định tự động bằng MineMapValidator
public static class MinePhase1Builder
{
    private const string CavesSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Tileset/Caves.png";
    private const string MineDoorSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/Mine/Door Mine.png";

    private const string TilesFolder = "Assets/Tiles/Mining";
    private const string PrefabsRootFolder = "Assets/Prefabs/Mining";
    private const string MapsPrefabFolder = "Assets/Prefabs/Mining/Maps";
    private const string DataRootFolder = "Assets/Data/Mining";
    private const string MapDataFolder = "Assets/Data/Mining/Maps";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";

    private const string FloorTileAssetPath = TilesFolder + "/MineFloorTile.asset";
    private const string WallTileAssetPath = TilesFolder + "/MineWallTile.asset";
    private const string OpenChamberPrefabPath = MapsPrefabFolder + "/MineMap_OpenChamber.prefab";
    private const string MineEntrancePrefabPath = PrefabsRootFolder + "/MineEntrance.prefab";
    private const string MineExitLadderOutPrefabPath = PrefabsRootFolder + "/Props/MineExitLadderOut.prefab";

    private const string OpenChamberMapDataPath = MapDataFolder + "/MineMap_OpenChamber.asset";
    private const string Floor01DataPath = FloorDataFolder + "/MineFloor_01.asset";
    private const string FloorDatabasePath = DataRootFolder + "/MineFloorDatabase.asset";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";

    private const int InteractableLayer = 8;

    [MenuItem("Tools/Mining/Build Phase 1 Assets")]
    public static void BuildPhase1Assets()
    {
        EnsureFolder(TilesFolder);
        EnsureFolder(PrefabsRootFolder);
        EnsureFolder(MapsPrefabFolder);
        EnsureFolder(DataRootFolder);
        EnsureFolder(MapDataFolder);
        EnsureFolder(FloorDataFolder);

        // 1. Tạo Tile sàn & tường từ Caves.png
        Tile floorTile = CreateOrUpdateCaveTile(FloorTileAssetPath, preferredSpriteName: "Caves_5", fallbackIndex: 0, new Color(0.55f, 0.50f, 0.48f, 1f));
        Tile wallTile = CreateOrUpdateCaveTile(WallTileAssetPath, preferredSpriteName: "Caves_0", fallbackIndex: 1, new Color(0.30f, 0.27f, 0.29f, 1f));
        Sprite doorSprite = LoadSpriteFromSheet(MineDoorSheetPath, "Door Mine_0", 0);

        // 2. Tạo Prefab bản đồ mẫu OpenChamber (18x14)
        MineMapInstance openChamberPrefab = BuildOpenChamberPrefab(floorTile, wallTile, doorSprite);

        // 3. Tạo Prefab MineEntrance (kéo vào Main.unity)
        BuildMineEntrancePrefab(doorSprite);

        // 4. Tạo ScriptableObjects: MineMapData, MineFloorData (Tầng 1), MineFloorDatabase
        MineMapData mapData = CreateOrUpdateMapData(openChamberPrefab);
        MineFloorData floor01 = CreateOrUpdateFloor01Data(mapData);
        MineFloorDatabase database = CreateOrUpdateFloorDatabase(floor01);

        // 5. Tạo Scene Mine.unity & đăng ký Build Settings
        BuildMineScene(database);
        RegisterSceneInBuildSettings(MineScenePath);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 6. Chạy kiểm định ngay bằng MineMapValidator
        ValidateFloorDatabase();

        Debug.Log("<color=green>[MinePhase1Builder]</color> Đã dựng xong toàn bộ tài nguyên Phase 1! Hãy kéo 'Assets/Prefabs/Mining/MineEntrance.prefab' vào vị trí mong muốn trên Scene Main để bắt đầu kiểm thử.");
    }

    [MenuItem("Tools/Mining/Validate Mine Floor Database")]
    public static void ValidateFloorDatabase()
    {
        MineFloorDatabase database = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (database == null)
        {
            Debug.LogWarning($"[MinePhase1Builder] Không tìm thấy MineFloorDatabase tại '{FloorDatabasePath}'. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước.");
            return;
        }

        int passCount = 0;
        int failCount = 0;

        for (int i = 0; i < database.Floors.Count; i++)
        {
            MineFloorData floor = database.Floors[i];
            if (floor == null || floor.MapData == null || floor.MapData.MapPrefab == null)
            {
                Debug.LogError($"[MineValidator] Entry #{i} thiếu MineFloorData / MineMapData / MapPrefab.");
                failCount++;
                continue;
            }

            MineMapInstance tempInstance = Object.Instantiate(floor.MapData.MapPrefab, Vector3.zero, Quaternion.identity);
            tempInstance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                tempInstance.CollectSpawnPoints();
                MineSpawnPlan plan = BuildDeterministicPreviewPlan(tempInstance, floor.MapData, floor);
                MineMapValidationResult result = MineMapValidator.Validate(tempInstance, floor.MapData, floor, plan);

                if (result.IsValid)
                {
                    passCount++;
                    Debug.Log($"[MineValidator] <color=green>PASS</color> Tầng {floor.FloorNumber} ({floor.MapData.MapId}) – Reachable: {result.ReachableCells.Count} ô, Valid Exits: {result.ValidExitCells.Count}.");
                }
                else
                {
                    failCount++;
                    Debug.LogError($"[MineValidator] <color=red>FAIL</color> Tầng {floor.FloorNumber} ({floor.MapData.MapId}) – Lỗi: {string.Join(" | ", result.Errors)}");
                }

                if (result.Warnings.Count > 0)
                {
                    Debug.LogWarning($"[MineValidator] Cảnh báo Tầng {floor.FloorNumber}: {string.Join(" | ", result.Warnings)}");
                }
            }
            finally
            {
                Object.DestroyImmediate(tempInstance.gameObject);
            }
        }

        Debug.Log($"[MineValidator] Tổng kết: {passCount} PASS, {failCount} FAIL.");
    }

    private static MineSpawnPlan BuildDeterministicPreviewPlan(MineMapInstance map, MineMapData mapData, MineFloorData floorData)
    {
        MineSpawnPlan plan = new MineSpawnPlan();
        HashSet<Vector3Int> reserved = new HashSet<Vector3Int>();

        plan.EntryCell = map.EntryPoint != null ? map.WorldToCell(map.EntryPoint.transform.position) : Vector3Int.zero;
        reserved.Add(plan.EntryCell);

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

        Vector3Int entryBuffer = plan.EntryCell + Vector3Int.down;
        AddFirstAvailable(map, map.RockPoints, floorData.RockCountRange.x, reserved, entryBuffer, plan.PlannedRockCells);
        AddFirstAvailable(map, map.OrePoints, floorData.OreCountRange.x, reserved, entryBuffer, plan.PlannedOreCells);

        Vector3 entryWorld = map.GetCellCenterWorld(plan.EntryCell);
        for (int i = 0; i < map.EnemyPoints.Count && plan.PlannedEnemyCells.Count < floorData.EnemyCountRange.x; i++)
        {
            Vector3Int cell = map.WorldToCell(map.EnemyPoints[i].transform.position);
            if (!map.IsStructurallyWalkable(cell) || reserved.Contains(cell)) continue;
            if (Vector2.Distance(entryWorld, map.GetCellCenterWorld(cell)) <= mapData.SafeZoneRadius) continue;
            reserved.Add(cell);
            plan.PlannedEnemyCells.Add(cell);
        }

        return plan;
    }

    private static void AddFirstAvailable(
        MineMapInstance map,
        IReadOnlyList<MineSpawnPoint> points,
        int targetCount,
        HashSet<Vector3Int> reserved,
        Vector3Int entryBuffer,
        List<Vector3Int> output)
    {
        for (int i = 0; i < points.Count && output.Count < targetCount; i++)
        {
            Vector3Int cell = map.WorldToCell(points[i].transform.position);
            if (!map.IsStructurallyWalkable(cell) || cell == entryBuffer || !reserved.Add(cell)) continue;
            output.Add(cell);
        }
    }

    private static MineMapInstance BuildOpenChamberPrefab(Tile floorTile, Tile wallTile, Sprite doorSprite)
    {
        GameObject root = new GameObject("MineMap_OpenChamber");
        try
        {
            MineMapInstance mapInstance = root.AddComponent<MineMapInstance>();

            // 1. Grid (1x1 chuẩn project)
            GameObject gridGo = new GameObject("Grid");
            gridGo.transform.SetParent(root.transform, false);
            Grid grid = gridGo.AddComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            // FloorTilemap
            GameObject floorGo = new GameObject("FloorTilemap");
            floorGo.transform.SetParent(gridGo.transform, false);
            Tilemap floorTilemap = floorGo.AddComponent<Tilemap>();
            TilemapRenderer floorRenderer = floorGo.AddComponent<TilemapRenderer>();
            floorRenderer.sortingOrder = -10;

            // DecorTilemap (trống, sẵn sàng cho Designer trang trí)
            GameObject decorGo = new GameObject("DecorTilemap");
            decorGo.transform.SetParent(gridGo.transform, false);
            decorGo.AddComponent<Tilemap>();
            TilemapRenderer decorRenderer = decorGo.AddComponent<TilemapRenderer>();
            decorRenderer.sortingOrder = -5;

            // WallTilemap + CompositeCollider2D
            GameObject wallGo = new GameObject("WallTilemap");
            wallGo.transform.SetParent(gridGo.transform, false);
            Tilemap wallTilemap = wallGo.AddComponent<Tilemap>();
            TilemapRenderer wallRenderer = wallGo.AddComponent<TilemapRenderer>();
            wallRenderer.sortingOrder = -2;

            Rigidbody2D wallRb = wallGo.AddComponent<Rigidbody2D>();
            wallRb.bodyType = RigidbodyType2D.Static;
            TilemapCollider2D wallTileCollider = wallGo.AddComponent<TilemapCollider2D>();
            wallTileCollider.compositeOperation = Collider2D.CompositeOperation.Merge;
            CompositeCollider2D wallComposite = wallGo.AddComponent<CompositeCollider2D>();
            wallComposite.geometryType = CompositeCollider2D.GeometryType.Polygons;

            // Vẽ bản đồ 28x20: x in [-14, 13], y in [-10, 9]; viền tường dày 2 ô (lòng hang 24x16)
            const int minX = -14;
            const int maxX = 13;
            const int minY = -10;
            const int maxY = 9;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector3Int cell = new Vector3Int(x, y, 0);
                    floorTilemap.SetTile(cell, floorTile);

                    bool isBorderWall = x <= minX + 1 || x >= maxX - 1 || y <= minY + 1 || y >= maxY - 1;
                    // 2 trụ đá nhỏ đối xứng tạo điểm nhấn hang động mở
                    bool isPillar = (x == -5 && y == 0) || (x == 5 && y == 0);
                    if (isBorderWall || isPillar)
                    {
                        wallTilemap.SetTile(cell, wallTile);
                    }
                }
            }

            // 2. CameraBounds (28x20 world units — lớn hơn khung hình CameraFollow ở cả 16:9 và 21:9)
            GameObject boundsGo = new GameObject("CameraBounds");
            boundsGo.transform.SetParent(root.transform, false);

            Transform clampMin = new GameObject("ClampMin").transform;
            clampMin.SetParent(boundsGo.transform, false);
            clampMin.position = new Vector3(minX, minY, 0f);

            Transform clampMax = new GameObject("ClampMax").transform;
            clampMax.SetParent(boundsGo.transform, false);
            clampMax.position = new Vector3(maxX + 1, maxY + 1, 0f);

            // 3. StaticProps -> MineExitLadderOut (ngay vách trên Entry, đáy Stairs_4 nằm đúng ô spawn)
            GameObject propsGo = new GameObject("StaticProps");
            propsGo.transform.SetParent(root.transform, false);

            Vector3 returnDoorWorldPos = floorTilemap.GetCellCenterWorld(new Vector3Int(0, 7, 0));
            MineReturnDoor returnDoor = CreateReturnDoorInstance(propsGo.transform, returnDoorWorldPos, doorSprite);

            // 4. SpawnPoints
            GameObject spRoot = new GameObject("SpawnPoints");
            spRoot.transform.SetParent(root.transform, false);

            // EntryPoint
            CreateSpawnPoint(spRoot.transform, floorTilemap, "EntryPoint", new Vector3Int(0, 6, 0), MineSpawnPointType.Entry, required: true);

            // 3 Exit candidates (tất cả đều đi tới được qua BFS)
            Vector3Int[] exitCells =
            {
                new Vector3Int(-9, -6, 0),
                new Vector3Int(0, -7, 0),
                new Vector3Int(9, -6, 0)
            };
            CreateSpawnGroup(spRoot.transform, floorTilemap, "ExitCandidates", exitCells, MineSpawnPointType.Exit);

            // 16 Rock points (ngoài ô Entry và ô đệm phía dưới Entry)
            Vector3Int[] rockCells =
            {
                new Vector3Int(-10, 5, 0), new Vector3Int(-7, 5, 0), new Vector3Int(-4, 5, 0),
                new Vector3Int(4, 5, 0), new Vector3Int(7, 5, 0), new Vector3Int(10, 5, 0),
                new Vector3Int(-8, 2, 0), new Vector3Int(-3, 2, 0), new Vector3Int(3, 2, 0), new Vector3Int(8, 2, 0),
                new Vector3Int(-9, -1, 0), new Vector3Int(-2, -1, 0), new Vector3Int(2, -1, 0), new Vector3Int(9, -1, 0),
                new Vector3Int(-6, -5, 0), new Vector3Int(6, -5, 0)
            };
            CreateSpawnGroup(spRoot.transform, floorTilemap, "RockPoints", rockCells, MineSpawnPointType.Rock);

            // 6 Ore points
            Vector3Int[] oreCells =
            {
                new Vector3Int(-10, 2, 0), new Vector3Int(10, 2, 0),
                new Vector3Int(-10, -5, 0), new Vector3Int(-4, -7, 0),
                new Vector3Int(4, -7, 0), new Vector3Int(10, -5, 0)
            };
            CreateSpawnGroup(spRoot.transform, floorTilemap, "OrePoints", oreCells, MineSpawnPointType.Ore);

            // 4 Enemy points (xa hơn SafeZone 2.5f tính từ Entry (0, 6))
            Vector3Int[] enemyCells =
            {
                new Vector3Int(-6, -3, 0),
                new Vector3Int(6, -3, 0),
                new Vector3Int(-3, -6, 0),
                new Vector3Int(3, -6, 0)
            };
            CreateSpawnGroup(spRoot.transform, floorTilemap, "EnemyPoints", enemyCells, MineSpawnPointType.Enemy);

            mapInstance.ConfigureReferences(grid, floorTilemap, wallTilemap, clampMin, clampMax, returnDoor);

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, OpenChamberPrefabPath);
            return savedPrefab.GetComponent<MineMapInstance>();
        }
        finally
        {
            Object.DestroyImmediate(root);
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

    private static void BuildMineEntrancePrefab(Sprite doorSprite)
    {
        GameObject root = new GameObject("MineEntrance");
        try
        {
            root.layer = InteractableLayer;

            SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = doorSprite;
            sr.sortingOrder = 0;

            BoxCollider2D col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.4f, 1.4f);
            col.isTrigger = false;

            GameObject returnPoint = new GameObject("ReturnSpawnPoint");
            returnPoint.transform.SetParent(root.transform, false);
            returnPoint.transform.localPosition = new Vector3(0f, -1.6f, 0f);

            MineEntrance entrance = root.AddComponent<MineEntrance>();
            entrance.SetReturnSpawnPoint(returnPoint.transform);

            PrefabUtility.SaveAsPrefabAsset(root, MineEntrancePrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static MineMapData CreateOrUpdateMapData(MineMapInstance openChamberPrefab)
    {
        MineMapData data = AssetDatabase.LoadAssetAtPath<MineMapData>(OpenChamberMapDataPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<MineMapData>();
            AssetDatabase.CreateAsset(data, OpenChamberMapDataPath);
        }

        SerializedObject so = new SerializedObject(data);
        so.FindProperty("mapId").stringValue = "open_chamber";
        so.FindProperty("displayName").stringValue = "Open Chamber";
        so.FindProperty("layoutType").enumValueIndex = (int)MineMapLayoutType.OpenChamber;
        so.FindProperty("mapPrefab").objectReferenceValue = openChamberPrefab;
        so.FindProperty("safeZoneRadius").floatValue = 2.5f;
        so.FindProperty("recommendedMinRocks").intValue = 6;
        so.FindProperty("recommendedMaxRocks").intValue = 16;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);

        return data;
    }

    private static MineFloorData CreateOrUpdateFloor01Data(MineMapData mapData)
    {
        MineFloorData floor = AssetDatabase.LoadAssetAtPath<MineFloorData>(Floor01DataPath);
        if (floor == null)
        {
            floor = ScriptableObject.CreateInstance<MineFloorData>();
            AssetDatabase.CreateAsset(floor, Floor01DataPath);
        }

        SerializedObject so = new SerializedObject(floor);
        so.FindProperty("floorNumber").intValue = 1;
        so.FindProperty("floorType").enumValueIndex = (int)MineFloorType.Normal;
        so.FindProperty("mapData").objectReferenceValue = mapData;
        so.FindProperty("rockCountRange").vector2IntValue = new Vector2Int(8, 10);
        so.FindProperty("oreCountRange").vector2IntValue = new Vector2Int(0, 1);
        so.FindProperty("enemyCountRange").vector2IntValue = new Vector2Int(0, 0);
        so.FindProperty("exitCondition").enumValueIndex = (int)MineExitConditionType.BreakRocksChance;
        so.FindProperty("exitChancePerRock").floatValue = 0.25f;
        so.FindProperty("guaranteedExitAfterRocksBroken").intValue = 5;
        so.FindProperty("isElevatorCheckpoint").boolValue = true;
        so.FindProperty("hasRewardChest").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor);

        return floor;
    }

    private static MineFloorDatabase CreateOrUpdateFloorDatabase(MineFloorData floor01)
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<MineFloorDatabase>();
            AssetDatabase.CreateAsset(db, FloorDatabasePath);
        }

        SerializedObject so = new SerializedObject(db);
        SerializedProperty floorsProp = so.FindProperty("floors");
        if (floorsProp.arraySize == 0)
        {
            floorsProp.InsertArrayElementAtIndex(0);
            floorsProp.GetArrayElementAtIndex(0).objectReferenceValue = floor01;
        }
        else if (floorsProp.GetArrayElementAtIndex(0).objectReferenceValue == null)
        {
            floorsProp.GetArrayElementAtIndex(0).objectReferenceValue = floor01;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(db);
        return db;
    }

    private static void BuildMineScene(MineFloorDatabase database)
    {
        string previousScenePath = SceneManager.GetActiveScene().path;
        Scene mineScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(mineScene);

        try
        {
            // 1. Main Camera + CameraFollow (dùng chung từ Main) + URP 2D Camera Data
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.backgroundColor = new Color(0.08f, 0.07f, 0.10f, 1f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            CameraFollow camFollow = camGo.AddComponent<CameraFollow>();

            // Tạo sẵn 2 Transform biên gán vào CameraFollow giống Main.unity;
            // MineSystem sẽ cập nhật tọa độ 2 Transform này mỗi khi đổi tầng.
            Transform sceneClampMin = new GameObject("CameraClampMin").transform;
            sceneClampMin.SetParent(camGo.transform, false);
            sceneClampMin.position = new Vector3(-14f, -10f, 0f);

            Transform sceneClampMax = new GameObject("CameraClampMax").transform;
            sceneClampMax.SetParent(camGo.transform, false);
            sceneClampMax.position = new Vector3(14f, 10f, 0f);

            camFollow.clampMin = sceneClampMin;
            camFollow.clampMax = sceneClampMax;

            // 2. Global Light 2D (để Sprite-Lit-Default hiển thị rõ trong hang)
            GameObject lightGo = new GameObject("Global Light 2D");
            Light2D globalLight = lightGo.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;
            globalLight.intensity = 0.85f;
            globalLight.color = new Color(0.92f, 0.94f, 1f, 1f);

            // 3. MineSystem + MineMapGenerator + MapContainer
            GameObject mineSysGo = new GameObject("MineSystem");
            MineMapGenerator generator = mineSysGo.AddComponent<MineMapGenerator>();
            MineSystem mineSystem = mineSysGo.AddComponent<MineSystem>();

            GameObject mapContainer = new GameObject("MapContainer");
            mapContainer.transform.SetParent(mineSysGo.transform, false);

            SerializedObject genSo = new SerializedObject(generator);
            genSo.FindProperty("mapRootContainer").objectReferenceValue = mapContainer.transform;
            genSo.ApplyModifiedPropertiesWithoutUndo();

            mineSystem.ConfigureDependencies(database, generator, camFollow);

            // 4. EventSystem (đồng bộ InputSystemUIInputModule với Main.unity)
            GameObject eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
            eventSystemGo.AddComponent<InputSystemUIInputModule>();

            EditorSceneManager.SaveScene(mineScene, MineScenePath);
        }
        finally
        {
            EditorSceneManager.CloseScene(mineScene, removeScene: true);
            if (!string.IsNullOrEmpty(previousScenePath))
            {
                Scene prev = SceneManager.GetSceneByPath(previousScenePath);
                if (prev.IsValid()) SceneManager.SetActiveScene(prev);
            }
        }
    }

    private static void RegisterSceneInBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == scenePath)) return;

        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static void CreateSpawnGroup(
        Transform parent,
        Tilemap floorTilemap,
        string groupName,
        Vector3Int[] cells,
        MineSpawnPointType type)
    {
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
        string objName,
        Vector3Int cell,
        MineSpawnPointType type,
        bool required = false)
    {
        GameObject go = new GameObject(objName);
        go.transform.SetParent(parent, false);
        go.transform.position = floorTilemap.GetCellCenterWorld(cell);

        MineSpawnPoint point = go.AddComponent<MineSpawnPoint>();
        point.Configure(type, required);
    }

    private static Tile CreateOrUpdateCaveTile(string assetPath, string preferredSpriteName, int fallbackIndex, Color tintColor)
    {
        Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
        if (tile == null)
        {
            tile = ScriptableObject.CreateInstance<Tile>();
            AssetDatabase.CreateAsset(tile, assetPath);
        }

        tile.sprite = LoadSpriteFromSheet(CavesSheetPath, preferredSpriteName, fallbackIndex);
        tile.color = tintColor;
        tile.colliderType = Tile.ColliderType.Grid;
        EditorUtility.SetDirty(tile);
        return tile;
    }

    private static Sprite LoadSpriteFromSheet(string sheetPath, string preferredName, int fallbackIndex)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
        List<Sprite> sprites = new List<Sprite>();
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite s)
            {
                if (s.name == preferredName) return s;
                sprites.Add(s);
            }
        }

        if (sprites.Count == 0) return null;
        return sprites[Mathf.Clamp(fallbackIndex, 0, sprites.Count - 1)];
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
}
