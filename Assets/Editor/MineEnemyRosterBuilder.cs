using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Công cụ Editor P4 – Roster quái vật theo khu vực hầm mỏ (Earth / Ice / Lava).
// - Dựng 11 MineEnemyData + prefab quái mới từ sprite có sẵn trong 3rdAssetImport/.../Enemy (đã slice sẵn).
// - Mọi quái dùng chung AI cận chiến lao tới của MineEnemy (không có AI bắn xa / chui đất):
//   anim Bow / Throw a bomb / Attack / spitting chỉ là anim đòn đánh cận chiến.
// - Chỉ số gốc khác nhau theo vai trò trong cùng khu; độ khó theo khu do hệ số HP/Damage của MineFloorData lo.
// - Drop table quái riêng cho Ice / Lava / Golden Slime (dùng item đã có). Earth giữ DropTable_Monster_Common.
// - Idempotent: tìm-hoặc-tạo data, dựng lại prefab (giữ GUID), ghi đè entries drop table.
// MinePhase8Builder gọi EnsureRoster() trước khi seed khu vực; cũng chạy riêng được qua menu.
public static class MineEnemyRosterBuilder
{
    private const string EnemyRoot = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Enemy";
    private const string EnemiesDataFolder = "Assets/Data/Mining/Enemies";
    private const string EnemiesPrefabFolder = "Assets/Prefabs/Mining/Enemies";
    private const string MonsterDropFolder = "Assets/Data/DropTables/Monsters";
    private const string DropTableMonsterCommonPath = "Assets/Data/DropTables/Foraging/DropTable_Monster_Common.asset";

    // Kết quả để MinePhase8Builder dựng bậc quái theo khu.
    public class Roster
    {
        // Earth
        public GameObject GreenSlime, PurpleSlime, SpearGoblin, PinkSprout, Duggy, MossyMyconid;
        // Ice
        public GameObject FrostSlime, BigFrostSlime, FrostMyconid, FrostSprout, ArcherGoblin;
        // Lava
        public GameObject EmberMyconid, ShadowSlime, VenomBloom, BombGoblin, GoldenSlime;
    }

    // Thông số một loại quái (đường dẫn sheet tương đối với EnemyRoot).
    private class EnemySpec
    {
        public string Key;              // hậu tố tên asset: EnemyData_<Key>, MineEnemy_<Key>
        public string Id;
        public string DisplayName;
        public int Hp;
        public float Patrol, Chase, KnockbackRes;
        public int Damage, Contact;
        public float KnockbackToPlayer = 5.5f;
        public float Range = 1.2f, Windup = 0.3f, Cooldown = 1.0f, Lunge = 4.5f, LungeDuration = 0.12f;
        public float Detect = 5.5f, LoseAggro = 8.5f;
        public float Scale = 1.35f, Body = 0.30f, Hurtbox = 0.48f;
        public string Folder;
        public string Idle, Walk, Attack, Hurt, Death;
        public DropTable Drop;
    }

    [MenuItem("Tools/Mining/Build Enemy Roster (P4)")]
    public static void BuildMenu()
    {
        Roster roster = EnsureRoster();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int count = 0;
        foreach (GameObject go in new[]
                 {
                     roster.PinkSprout, roster.Duggy, roster.MossyMyconid,
                     roster.FrostSlime, roster.BigFrostSlime, roster.FrostMyconid, roster.FrostSprout, roster.ArcherGoblin,
                     roster.EmberMyconid, roster.ShadowSlime, roster.VenomBloom, roster.BombGoblin, roster.GoldenSlime
                 })
        {
            if (go != null) count++;
        }
        Debug.Log($"<color=green>[MineEnemyRosterBuilder]</color> Đã dựng {count}/13 quái mới. Chạy 'Build Phase 8 Zones' để áp vào các tầng.");
    }

    public static Roster EnsureRoster()
    {
        EnsureFolder(EnemiesDataFolder);
        EnsureFolder(EnemiesPrefabFolder);
        EnsureFolder(MonsterDropFolder);

        DropTable earthDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableMonsterCommonPath);

        DropTable iceDrop = WriteDropTable($"{MonsterDropFolder}/DropTable_Monster_Ice.asset",
            Main("Bone", 1, 2, 0.6f),
            Extra("Leather", 1, 1, 0.35f),
            Extra("Frost Ore", 1, 1, 0.12f),
            Extra("Amethyst", 1, 1, 0.04f));

        DropTable lavaDrop = WriteDropTable($"{MonsterDropFolder}/DropTable_Monster_Lava.asset",
            Main("Bone", 1, 2, 0.6f),
            Extra("Bag Bomb", 1, 1, 0.15f),
            Extra("Crimson Ore", 1, 1, 0.12f),
            Extra("Ruby", 1, 1, 0.04f));

        DropTable goldenDrop = WriteDropTable($"{MonsterDropFolder}/DropTable_Monster_GoldenSlime.asset",
            Main("Gold Ore", 2, 4, 1f),
            Extra("Topaz", 1, 1, 0.25f),
            Extra("Diamond", 1, 1, 0.05f));

        Roster r = new Roster
        {
            GreenSlime = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.GreenSlimePrefabPath),
            PurpleSlime = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.PurpleSlimePrefabPath),
            SpearGoblin = AssetDatabase.LoadAssetAtPath<GameObject>(MinePhase4Builder.SpearGoblinPrefabPath),

            // ---------- Earth ----------
            PinkSprout = Build(new EnemySpec
            {
                Key = "PinkSprout", Id = "pink_sprout_slime", DisplayName = "Slime Mầm Hồng",
                Hp = 28, Patrol = 1.4f, Chase = 2.5f, KnockbackRes = 0.05f, Damage = 8, Contact = 6,
                Range = 1.1f, Windup = 0.25f, Cooldown = 0.9f, Lunge = 5.2f,
                Body = 0.28f, Hurtbox = 0.46f,
                Folder = "Sprout Slime/Pink", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = earthDrop
            }),
            Duggy = Build(new EnemySpec
            {
                Key = "Duggy", Id = "duggy", DisplayName = "Duggy Đá",
                // P5: HP 80 → 70 (tầng 21–30 với kiếm Đồng cần 8 nhát → 7)
                Hp = 70, Patrol = 0.6f, Chase = 1.3f, KnockbackRes = 0.6f, Damage = 18, Contact = 10, KnockbackToPlayer = 6.5f,
                Range = 1.2f, Windup = 0.45f, Cooldown = 1.4f, Lunge = 3.2f,
                Body = 0.34f, Hurtbox = 0.52f,
                Folder = "Spike", Idle = "idle", Walk = "idle", Attack = "spitting", Hurt = "damage", Death = "dead",
                Drop = earthDrop
            }),
            MossyMyconid = Build(new EnemySpec
            {
                Key = "MossyMyconid", Id = "mossy_myconid", DisplayName = "Nấm Rêu",
                Hp = 50, Patrol = 1.0f, Chase = 2.1f, KnockbackRes = 0.2f, Damage = 13, Contact = 9,
                Range = 1.3f, Windup = 0.32f, Cooldown = 1.0f, Lunge = 4.6f,
                Folder = "Myconid/Green", Idle = "Idle", Walk = "Walk", Attack = "Attack", Hurt = "Damage", Death = "Dead",
                Drop = earthDrop
            }),

            // ---------- Ice ----------
            FrostSlime = Build(new EnemySpec
            {
                Key = "FrostSlime", Id = "frost_slime", DisplayName = "Slime Băng",
                Hp = 40, Patrol = 1.1f, Chase = 2.1f, KnockbackRes = 0.1f, Damage = 11, Contact = 8,
                Range = 1.15f, Windup = 0.3f, Cooldown = 1.0f, Lunge = 4.8f,
                Folder = "Slimes/Blue/Slime", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = iceDrop
            }),
            BigFrostSlime = Build(new EnemySpec
            {
                Key = "BigFrostSlime", Id = "big_frost_slime", DisplayName = "Big Slime Băng",
                Hp = 75, Patrol = 0.85f, Chase = 1.6f, KnockbackRes = 0.5f, Damage = 17, Contact = 12, KnockbackToPlayer = 6.2f,
                Range = 1.25f, Windup = 0.36f, Cooldown = 1.15f, Lunge = 4.0f,
                Scale = 1.45f, Body = 0.36f, Hurtbox = 0.56f,
                Folder = "Slimes/Blue/Big Slime", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = iceDrop
            }),
            FrostMyconid = Build(new EnemySpec
            {
                Key = "FrostMyconid", Id = "frost_myconid", DisplayName = "Nấm Băng",
                Hp = 55, Patrol = 1.0f, Chase = 2.2f, KnockbackRes = 0.2f, Damage = 14, Contact = 9,
                Range = 1.3f, Windup = 0.32f, Cooldown = 1.0f, Lunge = 4.6f,
                Folder = "Myconid/Blue", Idle = "Idle", Walk = "Walk", Attack = "Attack", Hurt = "Damage", Death = "Dead",
                Drop = iceDrop
            }),
            FrostSprout = Build(new EnemySpec
            {
                Key = "FrostSprout", Id = "frost_sprout_slime", DisplayName = "Slime Mầm Băng",
                Hp = 32, Patrol = 1.5f, Chase = 2.7f, KnockbackRes = 0.05f, Damage = 9, Contact = 7,
                Range = 1.1f, Windup = 0.24f, Cooldown = 0.85f, Lunge = 5.4f,
                Body = 0.28f, Hurtbox = 0.46f,
                Folder = "Sprout Slime/Blue", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = iceDrop
            }),
            ArcherGoblin = Build(new EnemySpec
            {
                // Không bắn xa: tầm đánh dài hơn chút, lao ngắn, anim Bow là đòn cận chiến
                Key = "ArcherGoblin", Id = "archer_goblin", DisplayName = "Goblin Cung",
                Hp = 48, Patrol = 1.4f, Chase = 2.5f, KnockbackRes = 0.15f, Damage = 17, Contact = 8,
                Range = 1.8f, Windup = 0.38f, Cooldown = 1.2f, Lunge = 2.0f, LungeDuration = 0.08f,
                Detect = 6.5f, LoseAggro = 9.5f,
                Folder = "Goblins/Archer Goblin", Idle = "Idle", Walk = "Walk", Attack = "Bow", Hurt = "Damage", Death = "Dead",
                Drop = iceDrop
            }),

            // ---------- Lava ----------
            EmberMyconid = Build(new EnemySpec
            {
                Key = "EmberMyconid", Id = "ember_myconid", DisplayName = "Nấm Lửa",
                Hp = 55, Patrol = 1.1f, Chase = 2.4f, KnockbackRes = 0.2f, Damage = 16, Contact = 10,
                Range = 1.3f, Windup = 0.28f, Cooldown = 0.9f, Lunge = 4.8f,
                Folder = "Myconid/Red", Idle = "Idle", Walk = "Walk", Attack = "Attack", Hurt = "Damage", Death = "Dead",
                Drop = lavaDrop
            }),
            ShadowSlime = Build(new EnemySpec
            {
                Key = "ShadowSlime", Id = "shadow_slime", DisplayName = "Slime Bóng Tối",
                // P5: HP 90 → 80 (tầng 91–100 với kiếm Frost cần 8 nhát → 7)
                Hp = 80, Patrol = 0.8f, Chase = 1.55f, KnockbackRes = 0.55f, Damage = 20, Contact = 14, KnockbackToPlayer = 6.5f,
                Range = 1.3f, Windup = 0.38f, Cooldown = 1.2f, Lunge = 4.0f,
                Scale = 1.5f, Body = 0.38f, Hurtbox = 0.58f,
                Folder = "Slimes/Black/Big Slime", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = lavaDrop
            }),
            VenomBloom = Build(new EnemySpec
            {
                // Gần như đứng yên, đánh rất đau; sheet chỉ 1 hướng nên luôn quay một phía
                Key = "VenomBloom", Id = "venom_bloom", DisplayName = "Hoa Độc",
                // P5: sát thương 24 → 20 (cuối Lava người chơi chỉ chịu được 5 đòn → 6)
                Hp = 70, Patrol = 0.3f, Chase = 0.6f, KnockbackRes = 0.9f, Damage = 20, Contact = 12, KnockbackToPlayer = 7f,
                Range = 1.6f, Windup = 0.5f, Cooldown = 1.6f, Lunge = 0f, LungeDuration = 0.05f,
                Detect = 4.5f, LoseAggro = 6.5f,
                Scale = 1.4f, Body = 0.32f, Hurtbox = 0.52f,
                Folder = "Venom Bloom/Purple", Idle = "Idle", Walk = "Idle", Attack = "Attack", Hurt = "Damage", Death = "Dead",
                Drop = lavaDrop
            }),
            BombGoblin = Build(new EnemySpec
            {
                Key = "BombGoblin", Id = "bomb_goblin", DisplayName = "Goblin Bom",
                Hp = 50, Patrol = 1.6f, Chase = 2.9f, KnockbackRes = 0.15f, Damage = 22, Contact = 10, KnockbackToPlayer = 7f,
                Range = 1.5f, Windup = 0.35f, Cooldown = 1.3f, Lunge = 5.0f,
                Detect = 6.5f, LoseAggro = 9.5f,
                Folder = "Goblins/Bomb Goblin", Idle = "Idle", Walk = "Walk", Attack = "Throw a bomb", Hurt = "Damage", Death = "Dead",
                Drop = lavaDrop
            }),
            GoldenSlime = Build(new EnemySpec
            {
                // Quái hiếm: yếu, nhanh, rơi vàng
                Key = "GoldenSlime", Id = "golden_slime", DisplayName = "Slime Vàng",
                Hp = 45, Patrol = 1.4f, Chase = 2.8f, KnockbackRes = 0.1f, Damage = 8, Contact = 6,
                Range = 1.15f, Windup = 0.3f, Cooldown = 1.0f, Lunge = 5.0f,
                Folder = "Slimes/Golden/Slime", Idle = "Idle", Walk = "Walk", Attack = "Walk", Hurt = "Damage", Death = "Dead",
                Drop = goldenDrop
            })
        };

        return r;
    }

    private static GameObject Build(EnemySpec s)
    {
        string root = $"{EnemyRoot}/{s.Folder}";
        string idle = $"{root}/{s.Idle}.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(idle) == null)
        {
            Debug.LogError($"[MineEnemyRosterBuilder] Thiếu sprite sheet '{idle}', bỏ qua '{s.Key}'.");
            return null;
        }

        MineEnemyData data = MinePhase4Builder.CreateOrUpdateEnemyData(
            assetPath: $"{EnemiesDataFolder}/EnemyData_{s.Key}.asset",
            enemyId: s.Id,
            displayName: s.DisplayName,
            maxHp: s.Hp,
            patrolSpeed: s.Patrol,
            chaseSpeed: s.Chase,
            knockbackResistance: s.KnockbackRes,
            attackDamage: s.Damage,
            contactDamage: s.Contact,
            knockbackForceToPlayer: s.KnockbackToPlayer,
            attackRange: s.Range,
            attackWindup: s.Windup,
            attackCooldown: s.Cooldown,
            lungeSpeed: s.Lunge,
            lungeDuration: s.LungeDuration,
            detectRange: s.Detect,
            loseAggroRange: s.LoseAggro,
            spriteScale: s.Scale,
            dropTable: s.Drop,
            idleSheetPath: idle,
            walkSheetPath: $"{root}/{s.Walk}.png",
            attackSheetPath: $"{root}/{s.Attack}.png",
            hurtSheetPath: $"{root}/{s.Hurt}.png",
            deathSheetPath: $"{root}/{s.Death}.png");

        return MinePhase4Builder.BuildEnemyPrefab(
            $"MineEnemy_{s.Key}",
            $"{EnemiesPrefabFolder}/MineEnemy_{s.Key}.prefab",
            data,
            s.Body,
            s.Hurtbox);
    }

    #region Drop Tables

    private struct EntrySpec
    {
        public string ItemName;
        public int Min, Max;
        public float Chance;
        public bool Luck;
    }

    private static EntrySpec Main(string item, int min, int max, float chance)
    {
        return new EntrySpec { ItemName = item, Min = min, Max = max, Chance = chance, Luck = false };
    }

    private static EntrySpec Extra(string item, int min, int max, float chance)
    {
        return new EntrySpec { ItemName = item, Min = min, Max = max, Chance = chance, Luck = true };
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
            ItemData item = FindItem(specs[i].ItemName);
            if (item == null)
            {
                Debug.LogWarning($"[MineEnemyRosterBuilder] Không tìm thấy item '{specs[i].ItemName}' cho '{Path.GetFileName(path)}', bỏ qua entry.");
                continue;
            }

            entries.InsertArrayElementAtIndex(index);
            SerializedProperty e = entries.GetArrayElementAtIndex(index);
            e.FindPropertyRelative("item").objectReferenceValue = item;
            e.FindPropertyRelative("minAmount").intValue = specs[i].Min;
            e.FindPropertyRelative("maxAmount").intValue = specs[i].Max;
            e.FindPropertyRelative("dropChance").floatValue = specs[i].Chance;
            e.FindPropertyRelative("affectedByLuck").boolValue = specs[i].Luck;
            e.FindPropertyRelative("affectedByToolLevel").boolValue = false;
            e.FindPropertyRelative("affectedByYieldBonus").boolValue = false;
            index++;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(table);
        return table;
    }

    private static readonly Dictionary<string, ItemData> ItemCache = new Dictionary<string, ItemData>();

    // Tìm ItemData theo đúng tên asset trong Assets/Data/InventoryItem (item nằm ở nhiều thư mục con khác nhau)
    private static ItemData FindItem(string assetName)
    {
        if (ItemCache.TryGetValue(assetName, out ItemData cached) && cached != null) return cached;

        string[] guids = AssetDatabase.FindAssets($"t:ItemData {assetName}", new[] { "Assets/Data/InventoryItem" });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (Path.GetFileNameWithoutExtension(path) != assetName) continue;

            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item != null)
            {
                ItemCache[assetName] = item;
                return item;
            }
        }
        return null;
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
