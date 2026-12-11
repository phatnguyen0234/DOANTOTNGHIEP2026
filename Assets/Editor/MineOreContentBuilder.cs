using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Công cụ Editor P3 – Quặng & khoáng vật theo khu vực hầm mỏ.
// - Tạo/cập nhật prefab quặng mới từ "stone with minerals.png": Coal, Gold (Earth/Lava),
//   Ice Crystal (Ice), Ruby & Obsidian (Lava); sửa hình quặng Sắt sang cột màu bạc cho khỏi trùng quặng Vàng.
// - Tạo/ghi đè drop table riêng cho từng loại quặng và đá thường của Ice/Lava (dùng item đã có sẵn).
// - Idempotent: prefab đã có thì mở ra sửa (giữ GUID & component khác), drop table ghi đè entries mỗi lần chạy.
// MinePhase8Builder gọi EnsureOreContent() trước khi seed khu vực; cũng chạy riêng được qua menu.
public static class MineOreContentBuilder
{
    private const string OreSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Objects/Exterior/Mine and Dungeon/stone with minerals.png";
    private const string RocksPrefabFolder = "Assets/Prefabs/Mining/Rocks";
    private const string DropTableFolder = "Assets/Data/DropTables/Rocks";
    private const string ResourceItemFolder = "Assets/Data/InventoryItem/Resource";
    private const int RockLayer = 7;

    public const string CopperOrePrefabPath = RocksPrefabFolder + "/MineOre_Copper.prefab";
    public const string IronOrePrefabPath = RocksPrefabFolder + "/MineOre_Iron.prefab";
    public const string CoalOrePrefabPath = RocksPrefabFolder + "/MineOre_Coal.prefab";
    public const string GoldOrePrefabPath = RocksPrefabFolder + "/MineOre_Gold.prefab";
    public const string IceCrystalPrefabPath = RocksPrefabFolder + "/MineNode_IceCrystal.prefab";
    public const string RubyNodePrefabPath = RocksPrefabFolder + "/MineNode_Ruby.prefab";
    public const string ObsidianNodePrefabPath = RocksPrefabFolder + "/MineNode_Obsidian.prefab";

    public const string DropTableBasicPath = DropTableFolder + "/DropTable_Rock_Basic.asset";
    public const string DropTableCopperPath = DropTableFolder + "/DropTable_Rock_Copper.asset";
    public const string DropTableIronPath = DropTableFolder + "/DropTable_Rock_Iron.asset";
    public const string DropTableGoldPath = DropTableFolder + "/DropTable_Rock_Gold.asset";
    public const string DropTableCoalPath = DropTableFolder + "/DropTable_Rock_Coal.asset";
    public const string DropTableIceCrystalPath = DropTableFolder + "/DropTable_Rock_IceCrystal.asset";
    public const string DropTableRubyPath = DropTableFolder + "/DropTable_Rock_Ruby.asset";
    public const string DropTableObsidianPath = DropTableFolder + "/DropTable_Rock_Obsidian.asset";
    public const string DropTableIceBasicPath = DropTableFolder + "/DropTable_Rock_IceBasic.asset";
    public const string DropTableLavaBasicPath = DropTableFolder + "/DropTable_Rock_LavaBasic.asset";

    // Tên sprite trên sheet "stone with minerals" (11 cột màu: 0 cam, 2 vàng, 3 bạc, 5 đỏ, 7 xanh, 8 đen...).
    // Hàng 0 (_0.._10): đá nhỏ có vân quặng; hàng tinh thể lớn: _22 + 2 * cột.
    private const string IronSpriteName = "stone with minerals_3";
    private const string CoalSpriteName = "stone with minerals_8";
    private const string GoldSpriteName = "stone with minerals_2";
    private const string IceCrystalSpriteName = "stone with minerals_36";
    private const string RubySpriteName = "stone with minerals_32";
    private const string ObsidianSpriteName = "stone with minerals_38";

    // Kết quả để builder khác dùng khi seed khu vực.
    public class OreContent
    {
        public Rock Copper, Iron, Coal, Gold, IceCrystal, Ruby, Obsidian;
        public DropTable BasicRock, IceBasicRock, LavaBasicRock;
    }

    [MenuItem("Tools/Mining/Build Ores & Minerals (P3)")]
    public static void BuildMenu()
    {
        OreContent content = EnsureOreContent();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int built = 0;
        foreach (Rock r in new[] { content.Coal, content.Gold, content.IceCrystal, content.Ruby, content.Obsidian })
        {
            if (r != null) built++;
        }
        Debug.Log($"<color=green>[MineOreContentBuilder]</color> Đã dựng {built}/5 prefab quặng mới và 6 drop table. Chạy 'Build Phase 8 Zones' để áp vào các tầng.");
    }

    public static OreContent EnsureOreContent()
    {
        EnsureFolder(RocksPrefabFolder);
        EnsureFolder(DropTableFolder);

        // 1. Drop table cho từng loại quặng (quặng chính chịu ảnh hưởng cấp cuốc & bonus sản lượng; đá quý chịu ảnh hưởng may mắn)
        DropTable coalTable = WriteDropTable(DropTableCoalPath,
            Main("Coal", 2, 3),
            Extra("Stone", 1, 2, 0.6f),
            Extra("Topaz", 1, 1, 0.03f));

        DropTable iceCrystalTable = WriteDropTable(DropTableIceCrystalPath,
            Main("Frost Ore", 1, 2),
            Extra("Amethyst", 1, 1, 0.20f),
            Extra("Sapphire", 1, 1, 0.12f),
            Extra("Diamond", 1, 1, 0.02f));

        DropTable rubyTable = WriteDropTable(DropTableRubyPath,
            Main("Crimson Ore", 1, 2),
            Extra("Ruby", 1, 1, 0.35f),
            Extra("Emerald", 1, 1, 0.10f),
            Extra("Diamond", 1, 1, 0.04f));

        DropTable obsidianTable = WriteDropTable(DropTableObsidianPath,
            Main("Obsidian Ore", 1, 2),
            Extra("Shadow Ore", 1, 1, 0.40f),
            Extra("Pink Sapphire", 1, 1, 0.08f),
            Extra("Diamond", 1, 1, 0.06f));

        // 2. Đá thường riêng cho Ice / Lava (Earth giữ DropTable_Rock_Basic)
        DropTable iceBasic = WriteDropTable(DropTableIceBasicPath,
            Main("Stone", 2, 4),
            Extra("Coal", 1, 1, 0.35f),
            Extra("Iron Ore", 1, 2, 0.30f),
            Extra("Frost Ore", 1, 1, 0.08f),
            Extra("Amethyst", 1, 1, 0.03f));

        DropTable lavaBasic = WriteDropTable(DropTableLavaBasicPath,
            Main("Stone", 2, 4),
            Extra("Coal", 1, 2, 0.40f),
            Extra("Gold Ore", 1, 1, 0.25f),
            Extra("Crimson Ore", 1, 1, 0.08f),
            Extra("Ruby", 1, 1, 0.03f));

        DropTable goldTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableGoldPath);
        DropTable ironTable = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableIronPath);

        // 3. Prefab quặng (maxHits của prefab là độ bền tối thiểu khi sinh trong hầm)
        OreContent content = new OreContent
        {
            Copper = LoadRock(CopperOrePrefabPath),
            Iron = BuildOrUpdateOrePrefab("MineOre_Iron", IronOrePrefabPath, IronSpriteName, ironTable, 3),
            Coal = BuildOrUpdateOrePrefab("MineOre_Coal", CoalOrePrefabPath, CoalSpriteName, coalTable, 2),
            Gold = BuildOrUpdateOrePrefab("MineOre_Gold", GoldOrePrefabPath, GoldSpriteName, goldTable, 4),
            IceCrystal = BuildOrUpdateOrePrefab("MineNode_IceCrystal", IceCrystalPrefabPath, IceCrystalSpriteName, iceCrystalTable, 4),
            // P5: Ruby 5 → 6, Obsidian 6 → 8 để cuốc Frost (5) cần 2 nhát, cuốc Crimson/Obsidian (6) mới đào nhanh
            Ruby = BuildOrUpdateOrePrefab("MineNode_Ruby", RubyNodePrefabPath, RubySpriteName, rubyTable, 6),
            Obsidian = BuildOrUpdateOrePrefab("MineNode_Obsidian", ObsidianNodePrefabPath, ObsidianSpriteName, obsidianTable, 8),
            BasicRock = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableBasicPath),
            IceBasicRock = iceBasic,
            LavaBasicRock = lavaBasic
        };

        return content;
    }

    #region Prefabs

    private static Rock BuildOrUpdateOrePrefab(string prefabName, string assetPath, string spriteName, DropTable dropTable, int maxHits)
    {
        Sprite sprite = LoadSprite(spriteName);
        if (sprite == null)
        {
            Debug.LogError($"[MineOreContentBuilder] Không tìm thấy sprite '{spriteName}' cho '{prefabName}'.");
            return LoadRock(assetPath);
        }

        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath) != null;
        GameObject root = exists ? PrefabUtility.LoadPrefabContents(assetPath) : new GameObject(prefabName);
        try
        {
            root.layer = RockLayer;

            SpriteRenderer sr = root.GetComponent<SpriteRenderer>();
            if (sr == null) sr = root.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 0;

            BoxCollider2D col = root.GetComponent<BoxCollider2D>();
            if (col == null)
            {
                col = root.AddComponent<BoxCollider2D>();
                col.size = new Vector2(0.85f, 0.75f);
            }
            col.isTrigger = false;

            Rock rock = root.GetComponent<Rock>();
            if (rock == null) rock = root.AddComponent<Rock>();

            SerializedObject so = new SerializedObject(rock);
            if (dropTable != null) so.FindProperty("dropTable").objectReferenceValue = dropTable;
            so.FindProperty("maxHits").intValue = Mathf.Max(1, maxHits);
            so.ApplyModifiedPropertiesWithoutUndo();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, assetPath);
            return saved != null ? saved.GetComponent<Rock>() : null;
        }
        finally
        {
            if (exists) PrefabUtility.UnloadPrefabContents(root);
            else Object.DestroyImmediate(root);
        }
    }

    private static Rock LoadRock(string path)
    {
        GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        return go != null ? go.GetComponent<Rock>() : null;
    }

    private static Dictionary<string, Sprite> oreSprites;

    private static Sprite LoadSprite(string spriteName)
    {
        if (oreSprites == null)
        {
            oreSprites = new Dictionary<string, Sprite>();
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(OreSheetPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is Sprite s) oreSprites[s.name] = s;
            }
        }
        return oreSprites.TryGetValue(spriteName, out Sprite sprite) ? sprite : null;
    }

    #endregion

    #region Drop Tables

    private struct EntrySpec
    {
        public string ItemName;
        public int Min, Max;
        public float Chance;
        public bool Luck, ToolLevel, Yield;
    }

    // Vật phẩm chính: chắc chắn rơi, tăng theo cấp cuốc & bonus sản lượng
    private static EntrySpec Main(string item, int min, int max)
    {
        return new EntrySpec { ItemName = item, Min = min, Max = max, Chance = 1f, Luck = false, ToolLevel = true, Yield = true };
    }

    // Vật phẩm phụ / đá quý: có tỉ lệ, tăng theo may mắn
    private static EntrySpec Extra(string item, int min, int max, float chance)
    {
        return new EntrySpec { ItemName = item, Min = min, Max = max, Chance = chance, Luck = true, ToolLevel = false, Yield = false };
    }

    private static DropTable WriteDropTable(string path, params EntrySpec[] specs)
    {
        DropTable table = AssetDatabase.LoadAssetAtPath<DropTable>(path);
        if (table == null)
        {
            table = ScriptableObject.CreateInstance<DropTable>();
            AssetDatabase.CreateAsset(table, path);
        }

        SerializedObject so = new SerializedObject(table);
        SerializedProperty entries = so.FindProperty("entries");
        entries.ClearArray();

        int index = 0;
        for (int i = 0; i < specs.Length; i++)
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>($"{ResourceItemFolder}/{specs[i].ItemName}.asset");
            if (item == null)
            {
                Debug.LogWarning($"[MineOreContentBuilder] Không tìm thấy item '{specs[i].ItemName}' cho '{Path.GetFileName(path)}', bỏ qua entry.");
                continue;
            }

            entries.InsertArrayElementAtIndex(index);
            SerializedProperty e = entries.GetArrayElementAtIndex(index);
            e.FindPropertyRelative("item").objectReferenceValue = item;
            e.FindPropertyRelative("minAmount").intValue = specs[i].Min;
            e.FindPropertyRelative("maxAmount").intValue = specs[i].Max;
            e.FindPropertyRelative("dropChance").floatValue = specs[i].Chance;
            e.FindPropertyRelative("affectedByLuck").boolValue = specs[i].Luck;
            e.FindPropertyRelative("affectedByToolLevel").boolValue = specs[i].ToolLevel;
            e.FindPropertyRelative("affectedByYieldBonus").boolValue = specs[i].Yield;
            index++;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(table);
        return table;
    }

    #endregion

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
