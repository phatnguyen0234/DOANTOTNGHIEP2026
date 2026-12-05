using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Công cụ Editor dựng tài nguyên Phase 2 – Mining Gameplay:
// - Tạo Prefab quặng MineOre_Copper.prefab (2 hits) và MineOre_Iron.prefab (3 hits) trên Layer 7 (Rock)
// - Cấu hình MineFloor_01.asset với Ground stones*.prefab + MineOre_Copper + DropTable_Rock_Basic/Copper
// - Bổ sung ItemDropSpawner, MineActionController và InventoryCanvas (Hotbar + Bag UI) vào Mine.unity
public static class MinePhase2Builder
{
    private const string OreSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/stone with minerals.png";
    private const string WorldItemPrefabPath = "Assets/Prefabs/WorldItem.prefab";
    private const string InventoryCanvasPrefabPath = "Assets/Prefabs/UI/Inventory/InventoryCanvas.prefab";

    private const string DropTableBasicPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Basic.asset";
    private const string DropTableCopperPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Copper.asset";
    private const string DropTableIronPath = "Assets/Data/DropTables/Rocks/DropTable_Rock_Iron.asset";

    private const string RocksPrefabFolder = "Assets/Prefabs/Mining/Rocks";
    private const string CopperOrePrefabPath = RocksPrefabFolder + "/MineOre_Copper.prefab";
    private const string IronOrePrefabPath = RocksPrefabFolder + "/MineOre_Iron.prefab";

    private const string Floor01DataPath = "Assets/Data/Mining/Floors/MineFloor_01.asset";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";

    private static readonly string[] ExistingRockPrefabPaths =
    {
        "Assets/Prefabs/Rock/Ground stones.prefab",
        "Assets/Prefabs/Rock/Ground stones_1.prefab",
        "Assets/Prefabs/Rock/Ground stones_2.prefab",
        "Assets/Prefabs/Rock/Ground stones_3.prefab"
    };

    private const int RockLayer = 7;

    [MenuItem("Tools/Mining/Build Phase 2 Gameplay Assets")]
    public static void BuildPhase2Assets()
    {
        EnsureFolder(RocksPrefabFolder);

        DropTable basicTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableBasicPath);
        DropTable copperTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableCopperPath);
        DropTable ironTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableIronPath);

        Sprite copperSprite = LoadSpriteFromSheet(OreSheetPath, "stone with minerals_0", 0);
        Sprite ironSprite = LoadSpriteFromSheet(OreSheetPath, "stone with minerals_2", 2);

        // 1. Tạo Prefab quặng Đồng & Sắt trên Layer 7 (Rock)
        Rock copperOrePrefab = BuildOrePrefab("MineOre_Copper", CopperOrePrefabPath, copperSprite, copperTable, durability: 2);
        Rock ironOrePrefab = BuildOrePrefab("MineOre_Iron", IronOrePrefabPath, ironSprite, ironTable, durability: 3);

        // 2. Cập nhật MineFloor_01.asset với đá thường + quặng đồng
        ConfigureFloor01(basicTable, copperTable, copperOrePrefab);

        // 3. Bổ sung ItemDropSpawner, MineActionController và InventoryCanvas (Hotbar) vào Mine.unity
        UpgradeMineScene();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"<color=green>[MinePhase2Builder]</color> Đã dựng xong tài nguyên Phase 2! Prefabs: '{CopperOrePrefabPath}', '{IronOrePrefabPath}' (Iron ready: {ironOrePrefab != null}). Hãy Play từ Scene Main và kiểm thử đào đá/quặng trong Mine.");
    }

    private static Rock BuildOrePrefab(string prefabName, string assetPath, Sprite sprite, DropTable dropTable, int durability)
    {
        GameObject root = new GameObject(prefabName);
        try
        {
            root.layer = RockLayer;

            SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 0;

            BoxCollider2D col = root.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.85f, 0.75f);
            col.isTrigger = false;

            Rock rock = root.AddComponent<Rock>();
            SerializedObject so = new SerializedObject(rock);
            so.FindProperty("dropTable").objectReferenceValue = dropTable;
            so.FindProperty("maxHits").intValue = Mathf.Max(1, durability);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, assetPath);
            return saved.GetComponent<Rock>();
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void ConfigureFloor01(DropTable basicTable, DropTable copperTable, Rock copperOrePrefab)
    {
        MineFloorData floor01 = AssetDatabase.LoadAssetAtPath<MineFloorData>(Floor01DataPath);
        if (floor01 == null)
        {
            Debug.LogWarning($"[MinePhase2Builder] Không tìm thấy '{Floor01DataPath}'. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước.");
            return;
        }

        List<Rock> rockPrefabs = new List<Rock>();
        for (int i = 0; i < ExistingRockPrefabPaths.Length; i++)
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(ExistingRockPrefabPaths[i]);
            if (go != null && go.TryGetComponent<Rock>(out Rock rockComp))
            {
                rockPrefabs.Add(rockComp);
            }
        }

        SerializedObject so = new SerializedObject(floor01);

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
        if (copperOrePrefab != null)
        {
            orePrefabsProp.InsertArrayElementAtIndex(0);
            orePrefabsProp.GetArrayElementAtIndex(0).objectReferenceValue = copperOrePrefab;
        }

        so.FindProperty("oreDropTable").objectReferenceValue = copperTable;
        so.FindProperty("oreDurability").intValue = 2;
        so.FindProperty("oreCountRange").vector2IntValue = new Vector2Int(2, 4);

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor01);
    }

    private static void UpgradeMineScene()
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase2Builder] Không tìm thấy Scene '{MineScenePath}'. Hãy chạy 'Tools/Mining/Build Phase 1 Assets' trước.");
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
            // 1. Gắn MineActionController trên MineSystem
            MineSystem mineSystem = FindComponentInScene<MineSystem>(mineScene);
            if (mineSystem != null)
            {
                MineActionController actionCtrl = mineSystem.GetComponent<MineActionController>();
                if (actionCtrl == null)
                {
                    actionCtrl = mineSystem.gameObject.AddComponent<MineActionController>();
                }

                SerializedObject actionSo = new SerializedObject(actionCtrl);
                actionSo.FindProperty("rockLayerMask").intValue = 1 << RockLayer;
                actionSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 2. Thêm ItemDropSpawner (gán WorldItem.prefab)
            ItemDropSpawner spawner = FindComponentInScene<ItemDropSpawner>(mineScene);
            if (spawner == null)
            {
                GameObject spawnerGo = new GameObject("ItemDropSpawner");
                spawner = spawnerGo.AddComponent<ItemDropSpawner>();
            }

            WorldItem worldItemPrefab = AssetDatabase.LoadAssetAtPath<WorldItem>(WorldItemPrefabPath);
            if (worldItemPrefab != null)
            {
                SerializedObject spawnerSo = new SerializedObject(spawner);
                spawnerSo.FindProperty("worldItemPrefab").objectReferenceValue = worldItemPrefab;
                spawnerSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // 3. Tái sử dụng InventoryCanvas.prefab (HotbarController + HotbarUI + InventoryUI)
            HotbarController existingHotbar = FindComponentInScene<HotbarController>(mineScene);
            if (existingHotbar == null)
            {
                GameObject invCanvasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(InventoryCanvasPrefabPath);
                if (invCanvasPrefab != null)
                {
                    PrefabUtility.InstantiatePrefab(invCanvasPrefab, mineScene);
                }
                else
                {
                    Debug.LogWarning($"[MinePhase2Builder] Không tìm thấy '{InventoryCanvasPrefabPath}' để hiển thị Hotbar trong Mine.unity.");
                }
            }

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
