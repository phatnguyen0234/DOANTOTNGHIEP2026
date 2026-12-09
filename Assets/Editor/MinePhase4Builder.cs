using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Công cụ Editor dựng trọn bộ tài nguyên Phase 4 – Quái vật, Chiến đấu, PlayerHealth & Knockout:
// - Đảm bảo Layer 9 = "Enemy" trong TagManager.asset
// - Sinh 3 MineEnemyData SO (GreenSlime, PurpleSlime, SpearGoblin) tự cắt 4 hướng từ spritesheet có sẵn
// - Sinh 3 Prefab quái vật tại Assets/Prefabs/Mining/Enemies/
// - Sinh Prefab VFX vệt chém MineSlashEffect.prefab
// - Tự gán enemyPrefabs cho các tầng MineFloor_03..09// - Cập nhật Scene Mine.unity với PlayerCombatController nối vào MineActionController
// - Chạy Stress Validation 100 lượt qua MinePhase7Builder
public static class MinePhase4Builder
{
    private const int EnemyLayer = 9;
    private const string EnemyLayerName = "Enemy";

    private const string EnemiesDataFolder = "Assets/Data/Mining/Enemies";
    private const string EnemiesPrefabFolder = "Assets/Prefabs/Mining/Enemies";
    private const string VfxPrefabFolder = "Assets/Prefabs/Mining/VFX";
    private const string FloorDataFolder = "Assets/Data/Mining/Floors";

    private const string DropTableMonsterPath = "Assets/Data/DropTables/Foraging/DropTable_Monster_Common.asset";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";

    private const string GreenSlimeRoot = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Enemy/Slimes/Green/Slime";
    private const string PurpleSlimeRoot = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Enemy/Slimes/Pupple/Big Slime";
    private const string SpearGoblinRoot = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Enemy/Goblins/Spear Goblin";

    public const string GreenSlimePrefabPath = EnemiesPrefabFolder + "/MineEnemy_GreenSlime.prefab";
    public const string PurpleSlimePrefabPath = EnemiesPrefabFolder + "/MineEnemy_PurpleSlime.prefab";
    public const string SpearGoblinPrefabPath = EnemiesPrefabFolder + "/MineEnemy_SpearGoblin.prefab";
    private const string SlashVfxPrefabPath = VfxPrefabFolder + "/MineSlashEffect.prefab";

    [MenuItem("Tools/Mining/Build Phase 4 Combat & Enemies")]
    public static void BuildPhase4Assets()
    {
        EnsureFolder(EnemiesDataFolder);
        EnsureFolder(EnemiesPrefabFolder);
        EnsureFolder(VfxPrefabFolder);

        // 1. Đảm bảo Layer 9 = "Enemy"
        EnsureEnemyLayerExists();

        DropTable monsterDrop = AssetDatabase.LoadAssetAtPath<DropTable>(DropTableMonsterPath);

        // 2. Tạo 3 MineEnemyData SO từ spritesheet có sẵn
        MineEnemyData greenSlimeData = CreateOrUpdateEnemyData(
            assetPath: EnemiesDataFolder + "/EnemyData_GreenSlime.asset",
            enemyId: "green_slime",
            displayName: "Slime Xanh",
            maxHp: 35,
            patrolSpeed: 1.1f,
            chaseSpeed: 2.0f,
            knockbackResistance: 0.10f,
            attackDamage: 10,
            contactDamage: 8,
            knockbackForceToPlayer: 5.2f,
            attackRange: 1.15f,
            attackWindup: 0.30f,
            attackCooldown: 1.0f,
            lungeSpeed: 4.8f,
            lungeDuration: 0.12f,
            detectRange: 5.5f,
            loseAggroRange: 8.5f,
            spriteScale: 1.35f,
            dropTable: monsterDrop,
            idleSheetPath: GreenSlimeRoot + "/Idle.png",
            walkSheetPath: GreenSlimeRoot + "/Walk.png",
            attackSheetPath: GreenSlimeRoot + "/Walk.png",
            hurtSheetPath: GreenSlimeRoot + "/Damage.png",
            deathSheetPath: GreenSlimeRoot + "/Dead.png");

        MineEnemyData purpleSlimeData = CreateOrUpdateEnemyData(
            assetPath: EnemiesDataFolder + "/EnemyData_PurpleSlime.asset",
            enemyId: "purple_big_slime",
            displayName: "Big Slime Tím",
            maxHp: 70,
            patrolSpeed: 0.9f,
            chaseSpeed: 1.65f,
            knockbackResistance: 0.45f,
            attackDamage: 16,
            contactDamage: 12,
            knockbackForceToPlayer: 6.2f,
            attackRange: 1.25f,
            attackWindup: 0.36f,
            attackCooldown: 1.15f,
            lungeSpeed: 4.0f,
            lungeDuration: 0.12f,
            detectRange: 6.0f,
            loseAggroRange: 9.0f,
            spriteScale: 1.45f,
            dropTable: monsterDrop,
            idleSheetPath: PurpleSlimeRoot + "/Idle.png",
            walkSheetPath: PurpleSlimeRoot + "/Walk.png",
            attackSheetPath: PurpleSlimeRoot + "/Walk.png",
            hurtSheetPath: PurpleSlimeRoot + "/Damage.png",
            deathSheetPath: PurpleSlimeRoot + "/Dead.png");

        MineEnemyData spearGoblinData = CreateOrUpdateEnemyData(
            assetPath: EnemiesDataFolder + "/EnemyData_SpearGoblin.asset",
            enemyId: "spear_goblin",
            displayName: "Goblin Giáo",
            maxHp: 55,
            patrolSpeed: 1.5f,
            chaseSpeed: 2.7f,
            knockbackResistance: 0.15f,
            attackDamage: 18,
            contactDamage: 10,
            knockbackForceToPlayer: 6.0f,
            attackRange: 1.65f,
            attackWindup: 0.28f,
            attackCooldown: 0.95f,
            lungeSpeed: 5.2f,
            lungeDuration: 0.14f,
            detectRange: 6.5f,
            loseAggroRange: 9.5f,
            spriteScale: 1.35f,
            dropTable: monsterDrop,
            idleSheetPath: SpearGoblinRoot + "/Idle.png",
            walkSheetPath: SpearGoblinRoot + "/Walk.png",
            attackSheetPath: SpearGoblinRoot + "/Spear.png",
            hurtSheetPath: SpearGoblinRoot + "/Damage.png",
            deathSheetPath: SpearGoblinRoot + "/Dead.png");

        // 3. Tạo 3 Prefab quái vật trên Layer 9 (Enemy)
        GameObject greenSlimePrefab = BuildEnemyPrefab("MineEnemy_GreenSlime", GreenSlimePrefabPath, greenSlimeData, bodyRadius: 0.30f, hurtboxRadius: 0.48f);
        GameObject purpleSlimePrefab = BuildEnemyPrefab("MineEnemy_PurpleSlime", PurpleSlimePrefabPath, purpleSlimeData, bodyRadius: 0.36f, hurtboxRadius: 0.56f);
        GameObject spearGoblinPrefab = BuildEnemyPrefab("MineEnemy_SpearGoblin", SpearGoblinPrefabPath, spearGoblinData, bodyRadius: 0.30f, hurtboxRadius: 0.50f);

        // 4. Tạo Slash VFX Prefab
        MineSlashEffect slashPrefab = BuildSlashEffectPrefab();

        // 5. Gán enemyPrefabs cho các tầng MineFloor_03..09 theo đường cong độ khó
        AssignEnemiesToFloor(3, new[] { greenSlimePrefab }, monsterDrop);
        AssignEnemiesToFloor(4, new[] { greenSlimePrefab }, monsterDrop);
        AssignEnemiesToFloor(6, new[] { greenSlimePrefab, purpleSlimePrefab }, monsterDrop);
        AssignEnemiesToFloor(7, new[] { purpleSlimePrefab, spearGoblinPrefab }, monsterDrop);
        AssignEnemiesToFloor(8, new[] { greenSlimePrefab, purpleSlimePrefab, spearGoblinPrefab }, monsterDrop);
        AssignEnemiesToFloor(9, new[] { purpleSlimePrefab, spearGoblinPrefab }, monsterDrop);

        // 6. Nâng cấp Mine.unity (PlayerCombatController + MineActionController)
        UpgradeMineScene(slashPrefab);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 7. Chạy lại kiểm định 10 tầng
        MinePhase7Builder.RunFull10FloorStressValidation();

        Debug.Log("<color=green>[MinePhase4Builder]</color> Đã dựng xong trọn bộ Phase 4 (Layer Enemy, 3 Enemy SO + Prefabs, Slash VFX, gán quái tầng 3–9 & nối PlayerCombatController vào Mine.unity)!");
    }

    private static void EnsureEnemyLayerExists()
    {
        UnityEngine.Object[] tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (tagManagerAssets == null || tagManagerAssets.Length == 0) return;

        SerializedObject tagManager = new SerializedObject(tagManagerAssets[0]);
        SerializedProperty layersProp = tagManager.FindProperty("layers");
        if (layersProp == null || layersProp.arraySize <= EnemyLayer) return;

        SerializedProperty layerSlot = layersProp.GetArrayElementAtIndex(EnemyLayer);
        if (string.IsNullOrEmpty(layerSlot.stringValue))
        {
            layerSlot.stringValue = EnemyLayerName;
            tagManager.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[MinePhase4Builder] Đã đăng ký Layer {EnemyLayer}: '{EnemyLayerName}' trong TagManager.");
        }
    }

    // internal: MineEnemyRosterBuilder (P4) dùng lại để dựng roster quái theo khu vực
    internal static MineEnemyData CreateOrUpdateEnemyData(
        string assetPath,
        string enemyId,
        string displayName,
        int maxHp,
        float patrolSpeed,
        float chaseSpeed,
        float knockbackResistance,
        int attackDamage,
        int contactDamage,
        float knockbackForceToPlayer,
        float attackRange,
        float attackWindup,
        float attackCooldown,
        float lungeSpeed,
        float lungeDuration,
        float detectRange,
        float loseAggroRange,
        float spriteScale,
        DropTable dropTable,
        string idleSheetPath,
        string walkSheetPath,
        string attackSheetPath,
        string hurtSheetPath,
        string deathSheetPath)
    {
        MineEnemyData data = AssetDatabase.LoadAssetAtPath<MineEnemyData>(assetPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<MineEnemyData>();
            AssetDatabase.CreateAsset(data, assetPath);
        }

        SerializedObject so = new SerializedObject(data);
        so.FindProperty("enemyId").stringValue = enemyId;
        so.FindProperty("displayName").stringValue = displayName;
        so.FindProperty("maxHp").intValue = maxHp;
        so.FindProperty("patrolSpeed").floatValue = patrolSpeed;
        so.FindProperty("chaseSpeed").floatValue = chaseSpeed;
        so.FindProperty("knockbackResistance").floatValue = knockbackResistance;

        so.FindProperty("attackDamage").intValue = attackDamage;
        so.FindProperty("contactDamage").intValue = contactDamage;
        so.FindProperty("knockbackForceToPlayer").floatValue = knockbackForceToPlayer;
        so.FindProperty("attackRange").floatValue = attackRange;
        so.FindProperty("attackWindup").floatValue = attackWindup;
        so.FindProperty("attackCooldown").floatValue = attackCooldown;
        so.FindProperty("lungeSpeed").floatValue = lungeSpeed;
        so.FindProperty("lungeDuration").floatValue = lungeDuration;

        so.FindProperty("detectRange").floatValue = detectRange;
        so.FindProperty("loseAggroRange").floatValue = loseAggroRange;
        so.FindProperty("patrolRadius").floatValue = 2.5f;
        so.FindProperty("idleDurationRange").vector2Value = new Vector2(1.0f, 2.2f);
        so.FindProperty("hurtStunDuration").floatValue = 0.18f;
        so.FindProperty("deathDuration").floatValue = 0.38f;
        so.FindProperty("defaultDropTable").objectReferenceValue = dropTable;

        so.FindProperty("spriteScale").floatValue = spriteScale;
        so.FindProperty("tintColor").colorValue = Color.white;
        so.FindProperty("idleFps").floatValue = 6f;
        so.FindProperty("walkFps").floatValue = 8f;
        so.FindProperty("attackFps").floatValue = 11f;
        so.FindProperty("hurtFps").floatValue = 10f;
        so.FindProperty("deathFps").floatValue = 8f;

        WriteDirectionalFrames(so.FindProperty("idleFrames"), ExtractDirectionalFrames(idleSheetPath));
        WriteDirectionalFrames(so.FindProperty("walkFrames"), ExtractDirectionalFrames(walkSheetPath));
        WriteDirectionalFrames(so.FindProperty("attackFrames"), ExtractDirectionalFrames(attackSheetPath));
        WriteDirectionalFrames(so.FindProperty("hurtFrames"), ExtractDirectionalFrames(hurtSheetPath));
        WriteDirectionalFrames(so.FindProperty("deathFrames"), ExtractDirectionalFrames(deathSheetPath));

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(data);
        return data;
    }

    internal static GameObject BuildEnemyPrefab(
        string prefabName,
        string assetPath,
        MineEnemyData data,
        float bodyRadius,
        float hurtboxRadius)
    {
        GameObject root = new GameObject(prefabName);
        try
        {
            root.layer = EnemyLayer;

            Rigidbody2D rb = root.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.linearDamping = 6f;

            // Collider thân gọn để trượt mượt quanh góc tường/đá
            CircleCollider2D bodyCol = root.AddComponent<CircleCollider2D>();
            bodyCol.radius = bodyRadius;
            bodyCol.offset = new Vector2(0f, -0.10f);
            bodyCol.isTrigger = false;

            // Visual child + SpriteAnimator
            GameObject visualGo = new GameObject("Visual");
            visualGo.transform.SetParent(root.transform, false);
            visualGo.layer = EnemyLayer;

            SpriteRenderer sr = visualGo.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 5;
            if (data != null && data.IdleFrames != null && data.IdleFrames.down != null && data.IdleFrames.down.Length > 0)
            {
                sr.sprite = data.IdleFrames.down[0];
            }
            visualGo.transform.localScale = Vector3.one * (data != null ? data.SpriteScale : 1.35f);

            MineEnemySpriteAnimator spriteAnim = visualGo.AddComponent<MineEnemySpriteAnimator>();

            // Hurtbox trigger rộng hơn chút giúp cảm giác đánh trúng mượt mà
            GameObject hurtboxGo = new GameObject("Hurtbox");
            hurtboxGo.transform.SetParent(root.transform, false);
            hurtboxGo.layer = EnemyLayer;
            CircleCollider2D hurtCol = hurtboxGo.AddComponent<CircleCollider2D>();
            hurtCol.radius = hurtboxRadius;
            hurtCol.isTrigger = true;

            MineEnemyHealthBar healthBar = root.AddComponent<MineEnemyHealthBar>();
            MineEnemy enemy = root.AddComponent<MineEnemy>();

            SerializedObject enemySo = new SerializedObject(enemy);
            enemySo.FindProperty("enemyData").objectReferenceValue = data;
            enemySo.FindProperty("rb").objectReferenceValue = rb;
            enemySo.FindProperty("spriteAnimator").objectReferenceValue = spriteAnim;
            enemySo.FindProperty("healthBar").objectReferenceValue = healthBar;

            int rockLayer = LayerMask.NameToLayer("Rock");
            int obsMask = (1 << 0) | (rockLayer >= 0 ? (1 << rockLayer) : 0);
            enemySo.FindProperty("obstacleMask").intValue = obsMask;
            enemySo.ApplyModifiedPropertiesWithoutUndo();

            return PrefabUtility.SaveAsPrefabAsset(root, assetPath);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static MineSlashEffect BuildSlashEffectPrefab()
    {
        GameObject root = new GameObject("MineSlashEffect");
        try
        {
            SpriteRenderer sr = root.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 25;
            root.AddComponent<MineSlashEffect>();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, SlashVfxPrefabPath);
            return saved.GetComponent<MineSlashEffect>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static void AssignEnemiesToFloor(int floorNumber, GameObject[] enemyPrefabs, DropTable fallbackDrop)
    {
        string path = $"{FloorDataFolder}/MineFloor_{floorNumber:00}.asset";
        MineFloorData floor = AssetDatabase.LoadAssetAtPath<MineFloorData>(path);
        if (floor == null)
        {
            Debug.LogWarning($"[MinePhase4Builder] Không tìm thấy '{path}' để gán quái.");
            return;
        }

        SerializedObject so = new SerializedObject(floor);
        SerializedProperty prefabsProp = so.FindProperty("enemyPrefabs");
        prefabsProp.ClearArray();

        if (enemyPrefabs != null)
        {
            int validIdx = 0;
            for (int i = 0; i < enemyPrefabs.Length; i++)
            {
                if (enemyPrefabs[i] == null) continue;
                prefabsProp.InsertArrayElementAtIndex(validIdx);
                prefabsProp.GetArrayElementAtIndex(validIdx).objectReferenceValue = enemyPrefabs[i];
                validIdx++;
            }
        }

        SerializedProperty dropProp = so.FindProperty("enemyDropTable");
        if (dropProp.objectReferenceValue == null && fallbackDrop != null)
        {
            dropProp.objectReferenceValue = fallbackDrop;
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(floor);
    }

    private static void UpgradeMineScene(MineSlashEffect slashPrefab)
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase4Builder] Không tìm thấy Scene '{MineScenePath}'. Hãy chạy Phase 1–3 Builder trước.");
            return;
        }

        Scene previousActive = SceneManager.GetActiveScene();
        Scene loadedMine = SceneManager.GetSceneByPath(MineScenePath);
        bool alreadyOpen = loadedMine.IsValid() && loadedMine.isLoaded;
        Scene mineScene = alreadyOpen
            ? loadedMine
            : EditorSceneManager.OpenScene(MineScenePath, OpenSceneMode.Additive);

        SceneManager.SetActiveScene(mineScene);

        try
        {
            MineSystem mineSystem = FindComponentInScene<MineSystem>(mineScene);
            if (mineSystem != null)
            {
                PlayerCombatController combatCtrl = mineSystem.GetComponent<PlayerCombatController>();
                if (combatCtrl == null)
                {
                    combatCtrl = mineSystem.gameObject.AddComponent<PlayerCombatController>();
                }

                SerializedObject combatSo = new SerializedObject(combatCtrl);
                combatSo.FindProperty("enemyLayerMask").intValue = 1 << EnemyLayer;
                combatSo.FindProperty("slashEffectPrefab").objectReferenceValue = slashPrefab;
                combatSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(combatCtrl);

                MineActionController actionCtrl = mineSystem.GetComponent<MineActionController>();
                if (actionCtrl == null)
                {
                    actionCtrl = mineSystem.gameObject.AddComponent<MineActionController>();
                }

                SerializedObject actionSo = new SerializedObject(actionCtrl);
                actionSo.FindProperty("combatController").objectReferenceValue = combatCtrl;
                actionSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(actionCtrl);
            }

            EditorSceneManager.MarkSceneDirty(mineScene);
            EditorSceneManager.SaveScene(mineScene);
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(mineScene, removeScene: true);
            }

            if (previousActive.IsValid() && previousActive.isLoaded)
            {
                SceneManager.SetActiveScene(previousActive);
            }
        }
    }

    // Gom nhóm sprite trong spritesheet 4 hàng (Down -> Up -> Right -> Left) theo dải tọa độ Y
    // để chống lệch vài pixel do Unity Automatic Slicing.
    private static EnemyDirectionalFrames ExtractDirectionalFrames(string sheetPath)
    {
        EnemyDirectionalFrames result = new EnemyDirectionalFrames();
        if (string.IsNullOrEmpty(sheetPath)) return result;

        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
        List<Sprite> sprites = new List<Sprite>();
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Sprite s)
            {
                sprites.Add(s);
            }
        }

        if (sprites.Count == 0)
        {
            Debug.LogWarning($"[MinePhase4Builder] Không tìm thấy sprite nào tại '{sheetPath}'.");
            return result;
        }

        // Sắp xếp từ trên xuống dưới theo tâm Y, gom vào các dải hàng (ngưỡng chênh lệch 14px)
        sprites.Sort((a, b) => b.rect.center.y.CompareTo(a.rect.center.y));

        List<List<Sprite>> rows = new List<List<Sprite>>();
        for (int i = 0; i < sprites.Count; i++)
        {
            Sprite s = sprites[i];
            float cy = s.rect.center.y;

            List<Sprite> matchedRow = null;
            for (int r = 0; r < rows.Count; r++)
            {
                float rowAvgY = rows[r][0].rect.center.y;
                if (Mathf.Abs(cy - rowAvgY) <= 14f)
                {
                    matchedRow = rows[r];
                    break;
                }
            }

            if (matchedRow == null)
            {
                matchedRow = new List<Sprite>();
                rows.Add(matchedRow);
            }
            matchedRow.Add(s);
        }

        // Sắp xếp các hàng từ trên xuống dưới, từng hàng từ trái sang phải theo rect.x
        rows.Sort((a, b) => b[0].rect.center.y.CompareTo(a[0].rect.center.y));
        for (int r = 0; r < rows.Count; r++)
        {
            rows[r].Sort((a, b) => a.rect.x.CompareTo(b.rect.x));
        }

        // Chuẩn Farm RPG Tiny Asset Pack: Row 0 = Down, Row 1 = Up, Row 2 = Right, Row 3 = Left
        if (rows.Count >= 1) result.down = rows[0].ToArray();
        if (rows.Count >= 2) result.up = rows[1].ToArray();
        if (rows.Count >= 3) result.right = rows[2].ToArray();
        if (rows.Count >= 4) result.left = rows[3].ToArray();

        return result;
    }

    private static void WriteDirectionalFrames(SerializedProperty prop, EnemyDirectionalFrames frames)
    {
        if (prop == null || frames == null) return;
        WriteSpriteArray(prop.FindPropertyRelative("down"), frames.down);
        WriteSpriteArray(prop.FindPropertyRelative("up"), frames.up);
        WriteSpriteArray(prop.FindPropertyRelative("right"), frames.right);
        WriteSpriteArray(prop.FindPropertyRelative("left"), frames.left);
    }

    private static void WriteSpriteArray(SerializedProperty arrayProp, Sprite[] sprites)
    {
        if (arrayProp == null) return;
        arrayProp.ClearArray();
        if (sprites == null) return;

        for (int i = 0; i < sprites.Length; i++)
        {
            arrayProp.InsertArrayElementAtIndex(i);
            arrayProp.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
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
