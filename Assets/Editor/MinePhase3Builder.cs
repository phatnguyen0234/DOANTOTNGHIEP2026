using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Công cụ Editor dựng tài nguyên Phase 3 – Exit & Floor Transition:
// - Tạo MineExitLadder.prefab (Layer 8: Interactable, sprite Stairs_0)
// - Tạo tầng mẫu MineFloor_02.asset và MineFloor_03.asset và nối vào MineFloorDatabase.asset (để kiểm thử 1 -> 2 -> 3)
// - Bổ sung MineExitController và Canvas ScreenFader vào Mine.unity (không chạm vào MineMap_OpenChamber.prefab)
public static class MinePhase3Builder
{
    private const string StairsSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/Mine/Stairs.png";
    private const string PropsPrefabFolder = "Assets/Prefabs/Mining/Props";
    private const string ExitLadderPrefabPath = PropsPrefabFolder + "/MineExitLadder.prefab";

    private const string OpenChamberMapDataPath = "Assets/Data/Mining/Maps/MineMap_OpenChamber.asset";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";
    private const string Floor02DataPath = FloorDataFolder + "/MineFloor_02.asset";
    private const string Floor03DataPath = FloorDataFolder + "/MineFloor_03.asset";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";

    private const string CopperOrePrefabPath = "Assets/Prefabs/Mining/Rocks/MineOre_Copper.prefab";
    private const string DropTableBasicPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Basic.asset";
    private const string DropTableCopperPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Copper.asset";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";

    private static readonly string[] ExistingRockPrefabPaths =
    {
        "Assets/Prefabs/Rock/Ground stones.prefab",
        "Assets/Prefabs/Rock/Ground stones_1.prefab",
        "Assets/Prefabs/Rock/Ground stones_2.prefab",
        "Assets/Prefabs/Rock/Ground stones_3.prefab"
    };

    private const int InteractableLayer = 8;

    [MenuItem("Tools/Mining/Build Phase 3 Exit & Transition Assets")]
    public static void BuildPhase3Assets()
    {
        EnsureFolder(PropsPrefabFolder);
        EnsureFolder(FloorDataFolder);

        // 1. Tạo MineExitLadder.prefab
        Sprite stairsSprite = LoadSpriteFromSheet(StairsSheetPath, "Stairs_0", 0);
        MineExitLadder exitLadderPrefab = BuildExitLadderPrefab(stairsSprite);

        // 2. Tạo MineFloor_02 & MineFloor_03 mẫu để kiểm thử chuyển tầng 1 -> 2 -> 3
        MineMapData openChamberMap = AssetDatabase.LoadAssetAtPath<MineMapData>(OpenChamberMapDataPath);
        if (openChamberMap != null)
        {
            MineFloorData floor02 = CreateOrUpdateSampleFloor(
                Floor02DataPath,
                floorNumber: 2,
                mapData: openChamberMap,
                rockRange: new Vector2Int(8, 11),
                oreRange: new Vector2Int(3, 5),
                exitChance: 0.2f,
                guaranteedAfterRocks: 6);

            MineFloorData floor03 = CreateOrUpdateSampleFloor(
                Floor03DataPath,
                floorNumber: 3,
                mapData: openChamberMap,
                rockRange: new Vector2Int(9, 12),
                oreRange: new Vector2Int(3, 5),
                exitChance: 0.2f,
                guaranteedAfterRocks: 6);

            RegisterFloorsInDatabase(floor02, floor03);
        }
        else
        {
            Debug.LogWarning($"[MinePhase3Builder] Không tìm thấy '{OpenChamberMapDataPath}'. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước.");
        }

        // 3. Bổ sung MineExitController và ScreenFader vào Mine.unity
        UpgradeMineScene(exitLadderPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Chạy lại Validator cho toàn bộ các tầng trong Database
        MinePhase1Builder.ValidateFloorDatabase();

        Debug.Log("<color=green>[MinePhase3Builder]</color> Đã dựng xong tài nguyên Phase 3! Hãy Play từ Scene Main, vào Mine và kiểm thử mở cầu thang chuyển liên tiếp Tầng 1 -> 2 -> 3.");
    }

    [MenuItem("Tools/Mining/Repair Mine Scene (Camera & Ladder)")]
    public static void RepairMineSceneAndLadder()
    {
        EnsureFolder(PropsPrefabFolder);

        Sprite stairsSprite = LoadSpriteFromSheet(StairsSheetPath, "Stairs_0", 0);
        MineExitLadder exitLadderPrefab = BuildExitLadderPrefab(stairsSprite);

        UpgradeMineScene(exitLadderPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("<color=green>[MinePhase3Builder]</color> Đã sửa xong Mine.unity (gắn CameraFollow, xóa bản đồ đặt trùng) và đồng bộ MineExitLadder.prefab (1.8x1.8, tầm tương tác 2.5).");
    }

    private static MineExitLadder BuildExitLadderPrefab(Sprite stairsSprite)
    {
        GameObject root = new GameObject("MineExitLadder");
        try
        {
            root.layer = InteractableLayer;

            SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = stairsSprite;
            sr.sortingOrder = 0;

            BoxCollider2D col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.8f, 1.8f);
            col.isTrigger = true;

            MineExitLadder ladder = root.AddComponent<MineExitLadder>();
            SerializedObject ladderSo = new SerializedObject(ladder);
            ladderSo.FindProperty("maxInteractDistance").floatValue = 2.5f;
            ladderSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, ExitLadderPrefabPath);
            return saved.GetComponent<MineExitLadder>();
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static MineFloorData CreateOrUpdateSampleFloor(
        string assetPath,
        int floorNumber,
        MineMapData mapData,
        Vector2Int rockRange,
        Vector2Int oreRange,
        float exitChance,
        int guaranteedAfterRocks)
    {
        MineFloorData floor = AssetDatabase.LoadAssetAtPath<MineFloorData>(assetPath);
        if (floor == null)
        {
            floor = ScriptableObject.CreateInstance<MineFloorData>();
            AssetDatabase.CreateAsset(floor, assetPath);
        }

        DropTable basicTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableBasicPath);
        DropTable copperTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableCopperPath);
        Rock copperOre = AssetDatabase.LoadAssetAtPath<GameObject>(CopperOrePrefabPath)?.GetComponent<Rock>();

        List<Rock> rockPrefabs = new List<Rock>();
        for (int i = 0; i < ExistingRockPrefabPaths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(ExistingRockPrefabPaths[i]);
            if (go != null && go.TryGetComponent<Rock>(out Rock rockComp))
            {
                rockPrefabs.Add(rockComp);
            }
        }

        SerializedObject so = new SerializedObject(floor);
        so.FindProperty("floorNumber").intValue = floorNumber;
        so.FindProperty("floorType").enumValueIndex = (int)MineFloorType.Normal;
        so.FindProperty("mapData").objectReferenceValue = mapData;
        so.FindProperty("rockCountRange").vector2IntValue = rockRange;
        so.FindProperty("oreCountRange").vector2IntValue = oreRange;
        so.FindProperty("enemyCountRange").vector2IntValue = Vector2Int.zero;

        SerializedProperty rockPrefabsProp = so.FindProperty("rockPrefabs");
        rockPrefabsProp.ClearArray();
        for (int i = 0; i < rockPrefabs.Count; i++)
        {
            rockPrefabsProp.InsertArrayElementAtIndex(i);
            rockPrefabsProp.GetArrayElementAtIndex(i).objectReferenceValue = rockPrefabs[i];
        }

        so.FindProperty("rockDropTable").objectReferenceValue = basicTable;
        so.FindProperty("rockDurability").intValue = 1;

        SerializedProperty orePrefabsProp = so.FindProperty("orePrefabs");
        orePrefabsProp.ClearArray();
        if (copperOre != null)
        {
            orePrefabsProp.InsertArrayElementAtIndex(0);
            orePrefabsProp.GetArrayElementAtIndex(0).objectReferenceValue = copperOre;
        }

        so.FindProperty("oreDropTable").objectReferenceValue = copperTable;
        so.FindProperty("oreDurability").intValue = 2;

        so.FindProperty("exitCondition").enumValueIndex = (int)MineExitConditionType.BreakRocksChance;
        so.FindProperty("exitChancePerRock").floatValue = exitChance;
        so.FindProperty("guaranteedExitAfterRocksBroken").intValue = guaranteedAfterRocks;
        so.FindProperty("isElevatorCheckpoint").boolValue = false;
        so.FindProperty("hasRewardChest").boolValue = false;

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor);
        return floor;
    }

    private static void RegisterFloorsInDatabase(params MineFloorData[] floorsToAdd)
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            Debug.LogWarning($"[MinePhase3Builder] Không tìm thấy '{FloorDatabasePath}'.");
            return;
        }

        SerializedObject so = new SerializedObject(db);
        SerializedProperty floorsProp = so.FindProperty("floors");

        for (int f = 0; f < floorsToAdd.Length; f++)
        {
            MineFloorData target = floorsToAdd[f];
            if (target == null) continue;

            bool exists = false;
            for (int i = 0; i < floorsProp.arraySize; i++)
            {
                MineFloorData existing = floorsProp.GetArrayElementAtIndex(i).objectReferenceValue as MineFloorData;
                if (existing != null && existing.FloorNumber == target.FloorNumber)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                int idx = floorsProp.arraySize;
                floorsProp.InsertArrayElementAtIndex(idx);
                floorsProp.GetArrayElementAtIndex(idx).objectReferenceValue = target;
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(db);
    }

    private static void UpgradeMineScene(MineExitLadder exitLadderPrefab)
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase3Builder] Không tìm thấy Scene '{MineScenePath}'. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước.");
            return;
        }

        Scene previousActive = SceneManager.GetActiveScene();
        bool alreadyOpen = previousActive.path == MineScenePath;
        Scene mineScene = alreadyOpen
            ? previousActive
            : EditorSceneManager.OpenScene(MineScenePath, OpenSceneMode.Additive);

        SceneManager.SetActiveScene(mineScene);

        try
        {
            // 1. Gắn MineExitController trên MineSystem
            MineSystem mineSystem = FindComponentInScene<MineSystem>(mineScene);
            if (mineSystem != null)
            {
                MineExitController exitController = mineSystem.GetComponent<MineExitController>();
                if (exitController == null)
                {
                    exitController = mineSystem.gameObject.AddComponent<MineExitController>();
                }

                exitController.ConfigurePrefab(exitLadderPrefab);

                SerializedObject sysSo = new SerializedObject(mineSystem);
                sysSo.FindProperty("exitController").objectReferenceValue = exitController;
                sysSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 2. Thêm ScreenFader Canvas nếu chưa có trong Mine.unity
            ScreenFader existingFader = FindComponentInScene<ScreenFader>(mineScene);
            if (existingFader == null)
            {
                CreateMineScreenFader();
            }

            // 3. Dọn bản đồ tĩnh đặt trùng ở Root và sửa CameraFollow (gỡ Missing Script cũ)
            RepairMineSceneCameraAndDuplicateMaps(mineScene, mineSystem);

            EditorSceneManager.MarkSceneDirty(mineScene);
            EditorSceneManager.SaveScene(mineScene);
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(mineScene, removeScene: true);
                if (previousActive.IsValid())
                {
                    SceneManager.SetActiveScene(previousActive);
                }
            }
        }
    }

    private static void CreateMineScreenFader()
    {
        GameObject canvasGo = new GameObject("MineScreenFader", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelGo = new GameObject("FadePanel", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        panelGo.transform.SetParent(canvasGo.transform, false);

        RectTransform panelRect = panelGo.GetComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        Image blackBg = panelGo.GetComponent<Image>();
        blackBg.color = Color.black;

        CanvasGroup cg = panelGo.GetComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.interactable = false;
        cg.blocksRaycasts = false;

        GameObject textGo = new GameObject("FadeText", typeof(RectTransform), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(panelGo.transform, false);

        RectTransform textRect = textGo.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = textGo.GetComponent<TextMeshProUGUI>();
        tmp.text = string.Empty;
        tmp.fontSize = 54f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;

        ScreenFader fader = canvasGo.AddComponent<ScreenFader>();
        fader.ConfigureReferences(cg, tmp);
    }

    private static void RepairMineSceneCameraAndDuplicateMaps(Scene mineScene, MineSystem mineSystem)
    {
        // 1. Xóa các MineMapInstance đặt tĩnh ngoài Root (không đụng tới prefab gốc)
        GameObject[] roots = mineScene.GetRootGameObjects();
        int removedStaticMaps = 0;
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;
            if (root.GetComponent<MineMapInstance>() != null)
            {
                Debug.Log($"[MinePhase3Builder] Đã xóa bản đồ tĩnh đặt trùng trong Mine.unity: '{root.name}'.");
                Object.DestroyImmediate(root);
                removedStaticMaps++;
            }
        }

        // 2. Gỡ Missing Script trên Main Camera và gắn lại CameraFollow (giữ nguyên CameraFollow.cs)
        Camera mainCam = FindMainCameraInScene(mineScene);
        if (mainCam == null)
        {
            Debug.LogWarning("[MinePhase3Builder] Không tìm thấy Main Camera trong Mine.unity.");
            return;
        }

        GameObject camGo = mainCam.gameObject;
        int removedMissing = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(camGo);
        if (removedMissing > 0)
        {
            Debug.Log($"[MinePhase3Builder] Đã gỡ {removedMissing} Missing Script khỏi '{camGo.name}'.");
        }

        CameraFollow camFollow = camGo.GetComponent<CameraFollow>();
        if (camFollow == null)
        {
            camFollow = camGo.AddComponent<CameraFollow>();
        }

        if (camFollow.clampMin == null)
        {
            Transform existingMin = camGo.transform.Find("CameraClampMin");
            if (existingMin == null)
            {
                existingMin = new GameObject("CameraClampMin").transform;
                existingMin.SetParent(camGo.transform, false);
                existingMin.position = new Vector3(-14f, -10f, 0f);
            }
            camFollow.clampMin = existingMin;
        }

        if (camFollow.clampMax == null)
        {
            Transform existingMax = camGo.transform.Find("CameraClampMax");
            if (existingMax == null)
            {
                existingMax = new GameObject("CameraClampMax").transform;
                existingMax.SetParent(camGo.transform, false);
                existingMax.position = new Vector3(14f, 10f, 0f);
            }
            camFollow.clampMax = existingMax;
        }

        EditorUtility.SetDirty(camFollow);

        if (mineSystem != null)
        {
            SerializedObject sysSo = new SerializedObject(mineSystem);
            sysSo.FindProperty("cameraFollow").objectReferenceValue = camFollow;
            sysSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mineSystem);
        }

        if (removedStaticMaps > 0 || removedMissing > 0)
        {
            Debug.Log($"[MinePhase3Builder] Hoàn tất dọn Mine.unity (xóa {removedStaticMaps} map trùng, gỡ {removedMissing} Missing Script, nối CameraFollow).");
        }
    }

    private static Camera FindMainCameraInScene(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        Camera fallback = null;
        for (int i = 0; i < roots.Length; i++)
        {
            Camera[] cams = roots[i].GetComponentsInChildren<Camera>(includeInactive: true);
            for (int j = 0; j < cams.Length; j++)
            {
                if (cams[j].CompareTag("MainCamera")) return cams[j];
                if (fallback == null) fallback = cams[j];
            }
        }
        return fallback;
    }

    private static T FindComponentInScene<T>(Scene scene) where T : Component
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            T comp = roots[i].GetComponentInChildren<T>(includeInactive: true);
            if (comp != null) return comp;
        }
        return null;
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
