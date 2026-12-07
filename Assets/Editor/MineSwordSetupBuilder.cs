using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;

// Công cụ Editor 1-click:
// 1. Re-slice Pre-made/Alex/Sword.png về đúng lưới 32x32 (10 cột x 3 hàng = 30 ô, sửa lỗi Automatic Slice 36 mảnh rời)
// 2. Sinh 4 AnimationClip chém kiếm (Sword_Down, Sword_Up, Sword_Right, Sword_Left) kèm AnimationEvent OnCompleteSword
// 3. Tự động thêm Trigger UseSword, Float SwordSpeed và BlendTree State "Sword" vào Player.controller
// 4. Tạo đủ 10 WeaponData ScriptableObject tại Assets/Data/Combat/Weapons/ và gắn vào 10 *Sword.asset
public static class MineSwordSetupBuilder
{
    private const string AlexSwordSheetPath = "Assets/3rdAssetImport/Farm RPG - Tiny Asset Pack - (All in One)/Character/Character/Pre-made/Alex/Sword.png";
    private const string PlayerAnimFolder = "Assets/Animation/Player";
    private const string PlayerControllerPath = PlayerAnimFolder + "/Player.controller";

    private const string WeaponDataFolder = "Assets/Data/Combat/Weapons";
    private const string SwordItemsFolder = "Assets/Data/InventoryItem/Weapon";

    private const int CellSize = 32;
    private const float SwordClipSampleRate = 30f; // 10 frames @ 30fps = ~0.33s mượt mà

    private struct SwordSpec
    {
        public string ItemAssetFileName;
        public string WeaponDataAssetName;
        public int Damage;
        public float Cooldown;
        public float Range;
        public Vector2 HitboxSize;
        public float Knockback;
        public float CritChance;
        public float CritMultiplier;
        public float AnimSpeed;
        public Color SlashColor;
        public float SlashScale;
        public string BonusNote;
        public string Description;
    }

    private static readonly SwordSpec[] AllSwordSpecs =
    {
        new SwordSpec
        {
            ItemAssetFileName = "Wooden Sword.asset",
            WeaponDataAssetName = "WeaponData_WoodenSword.asset",
            Damage = 12, Cooldown = 0.40f, Range = 1.30f, HitboxSize = new Vector2(1.55f, 1.25f),
            Knockback = 4.8f, CritChance = 0.05f, CritMultiplier = 1.5f, AnimSpeed = 1.00f,
            SlashColor = new Color(1.00f, 0.95f, 0.84f, 0.65f), SlashScale = 0.90f,
            BonusNote = "Vũ khí tập sự cho các tầng hầm đầu.",
            Description = "Thanh kiếm gỗ nhẹ nhàng dành cho người mới xuống hầm mỏ. Sát thương 12, tỉ lệ chí mạng 5%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Copper Sword.asset",
            WeaponDataAssetName = "WeaponData_CopperSword.asset",
            Damage = 18, Cooldown = 0.38f, Range = 1.35f, HitboxSize = new Vector2(1.65f, 1.30f),
            Knockback = 5.2f, CritChance = 0.06f, CritMultiplier = 1.5f, AnimSpeed = 1.05f,
            SlashColor = new Color(1.00f, 0.70f, 0.44f, 0.68f), SlashScale = 0.94f,
            BonusNote = "Đủ sức hạ Slime Xanh trong 2 nhát chém.",
            Description = "Thanh kiếm đồng rèn chắc tay, dễ dàng đối phó quái vật tầng nông. Sát thương 18, chí mạng 6%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Iron Sword.asset",
            WeaponDataAssetName = "WeaponData_IronSword.asset",
            Damage = 25, Cooldown = 0.36f, Range = 1.40f, HitboxSize = new Vector2(1.70f, 1.35f),
            Knockback = 5.8f, CritChance = 0.08f, CritMultiplier = 1.5f, AnimSpeed = 1.08f,
            SlashColor = new Color(0.85f, 0.93f, 1.00f, 0.70f), SlashScale = 0.98f,
            BonusNote = "Cân bằng giữa sát thương và lực đẩy lùi.",
            Description = "Lưỡi kiếm sắt sắc bén, thích hợp chinh phục tầng giữa hầm mỏ. Sát thương 25, chí mạng 8%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Golden Sword.asset",
            WeaponDataAssetName = "WeaponData_GoldenSword.asset",
            Damage = 34, Cooldown = 0.34f, Range = 1.45f, HitboxSize = new Vector2(1.75f, 1.40f),
            Knockback = 6.2f, CritChance = 0.12f, CritMultiplier = 1.6f, AnimSpeed = 1.12f,
            SlashColor = new Color(1.00f, 0.88f, 0.36f, 0.72f), SlashScale = 1.02f,
            BonusNote = "Tăng rõ tỉ lệ ra đòn chí mạng.",
            Description = "Thanh kiếm ánh kim linh hoạt với lực chém mạnh và độ chính xác cao. Sát thương 34, chí mạng 12%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Platinum Sword.asset",
            WeaponDataAssetName = "WeaponData_PlatinumSword.asset",
            Damage = 44, Cooldown = 0.32f, Range = 1.50f, HitboxSize = new Vector2(1.80f, 1.45f),
            Knockback = 6.6f, CritChance = 0.14f, CritMultiplier = 1.6f, AnimSpeed = 1.16f,
            SlashColor = new Color(0.90f, 0.97f, 1.00f, 0.75f), SlashScale = 1.05f,
            BonusNote = "Tốc độ chém nhanh, tầm vung rộng.",
            Description = "Kiếm bạch kim tinh luyện cho tốc độ vung nhanh và sát thương vượt trội. Sát thương 44, chí mạng 14%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Crimson Sword.asset",
            WeaponDataAssetName = "WeaponData_CrimsonSword.asset",
            Damage = 55, Cooldown = 0.31f, Range = 1.55f, HitboxSize = new Vector2(1.85f, 1.45f),
            Knockback = 7.0f, CritChance = 0.16f, CritMultiplier = 1.7f, AnimSpeed = 1.18f,
            SlashColor = new Color(1.00f, 0.30f, 0.35f, 0.78f), SlashScale = 1.08f,
            BonusNote = "Huyết kiếm rực lửa, sát thương bạo kích cao.",
            Description = "Thanh huyết kiếm rực cháy sức mạnh, dễ dàng càn quét tầng quái dày đặc. Sát thương 55, chí mạng 16%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Frost Sword.asset",
            WeaponDataAssetName = "WeaponData_FrostSword.asset",
            Damage = 64, Cooldown = 0.30f, Range = 1.55f, HitboxSize = new Vector2(1.90f, 1.50f),
            Knockback = 7.2f, CritChance = 0.18f, CritMultiplier = 1.7f, AnimSpeed = 1.20f,
            SlashColor = new Color(0.40f, 0.89f, 1.00f, 0.78f), SlashScale = 1.10f,
            BonusNote = "Lưỡi băng rộng, đẩy lùi mạnh đám đông.",
            Description = "Thanh kiếm hàn băng sắc lạnh với vùng chém rộng và lực đẩy lùi mạnh. Sát thương 64, chí mạng 18%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Shadow Sword.asset",
            WeaponDataAssetName = "WeaponData_ShadowSword.asset",
            Damage = 74, Cooldown = 0.28f, Range = 1.60f, HitboxSize = new Vector2(1.95f, 1.50f),
            Knockback = 7.4f, CritChance = 0.22f, CritMultiplier = 1.75f, AnimSpeed = 1.26f,
            SlashColor = new Color(0.64f, 0.36f, 1.00f, 0.80f), SlashScale = 1.12f,
            BonusNote = "Chém cực nhanh với tỉ lệ chí mạng 22%.",
            Description = "Thanh kiếm bóng tối ẩn chứa tốc độ đáng kinh ngạc và đòn chí mạng chí tử. Sát thương 74, chí mạng 22%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Fairy Sword.asset",
            WeaponDataAssetName = "WeaponData_FairySword.asset",
            Damage = 84, Cooldown = 0.26f, Range = 1.65f, HitboxSize = new Vector2(2.00f, 1.55f),
            Knockback = 7.6f, CritChance = 0.25f, CritMultiplier = 1.8f, AnimSpeed = 1.32f,
            SlashColor = new Color(1.00f, 0.55f, 0.88f, 0.80f), SlashScale = 1.15f,
            BonusNote = "Tốc độ tấn công nhanh nhất trong các thanh kiếm.",
            Description = "Thần kiếm tinh linh nhẹ tựa lông hồng nhưng ẩn chứa uy lực cực đại. Sát thương 84, chí mạng 25%."
        },
        new SwordSpec
        {
            ItemAssetFileName = "Obsidian Sword.asset",
            WeaponDataAssetName = "WeaponData_ObsidianSword.asset",
            Damage = 98, Cooldown = 0.28f, Range = 1.70f, HitboxSize = new Vector2(2.10f, 1.60f),
            Knockback = 8.5f, CritChance = 0.25f, CritMultiplier = 1.9f, AnimSpeed = 1.25f,
            SlashColor = new Color(0.48f, 0.23f, 1.00f, 0.84f), SlashScale = 1.20f,
            BonusNote = "Thanh kiếm tối thượng — sát thương & đẩy lùi cực đại.",
            Description = "Thanh kiếm rèn từ hắc diện thạch hiếm có với uy lực hủy diệt mọi quái vật hầm mỏ. Sát thương 98, chí mạng 25%."
        }
    };

    [MenuItem("Tools/Mining/Build Sword Data & Player Sword Animation")]
    public static void BuildAllSwordAssetsAndAnimation()
    {
        EnsureFolder(WeaponDataFolder);
        EnsureFolder(PlayerAnimFolder);

        // 1. Re-slice Alex/Sword.png thành lưới 32x32 chuẩn 10x3
        bool sliced = ResliceAlexSwordSheetGrid();

        // 2. Tạo 4 AnimationClip & đấu nối vào Player.controller
        if (sliced)
        {
            BuildSwordClipsAndWireController();
        }

        // 3. Tạo 10 WeaponData SO và gắn liên kết 2 chiều với 10 ItemData kiếm
        int updatedSwords = BuildAndLinkAllSwordWeaponData();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int validLinks = ValidateSwordTwoWayLinks();
        Debug.Log($"<color=green>[MineSwordSetupBuilder]</color> Hoàn tất! Đã cập nhật {updatedSwords}/{AllSwordSpecs.Length} thanh kiếm (Liên kết 2 chiều PASS: {validLinks}/{AllSwordSpecs.Length}) và dựng Animation chém kiếm 4 hướng vào Player.controller.");
    }

    [MenuItem("Tools/Mining/Sync Sword WeaponData <-> ItemData Only")]
    public static void SyncSwordWeaponDataLinksOnly()
    {
        EnsureFolder(WeaponDataFolder);

        int updatedSwords = BuildAndLinkAllSwordWeaponData();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        int validLinks = ValidateSwordTwoWayLinks();
        Debug.Log($"<color=green>[MineSwordSetupBuilder]</color> Đã đồng bộ WeaponData <-> ItemData cho {updatedSwords}/{AllSwordSpecs.Length} thanh kiếm (Kiểm định 2 chiều PASS: {validLinks}/{AllSwordSpecs.Length}).");
    }

    private static bool ResliceAlexSwordSheetGrid()
    {
        TextureImporter importer = AssetImporter.GetAtPath(AlexSwordSheetPath) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"[MineSwordSetupBuilder] Không tìm thấy spritesheet '{AlexSwordSheetPath}'.");
            return false;
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AlexSwordSheetPath);
        if (tex == null)
        {
            Debug.LogError($"[MineSwordSetupBuilder] Không tải được Texture2D tại '{AlexSwordSheetPath}'.");
            return false;
        }

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.spritePixelsPerUnit = 16f;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;

        int cols = Mathf.Max(1, tex.width / CellSize);
        int rows = Mathf.Max(1, tex.height / CellSize);

        SpriteDataProviderFactories factory = new SpriteDataProviderFactories();
        factory.Init();
        ISpriteEditorDataProvider dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
        dataProvider.InitSpriteEditorDataProvider();

        List<SpriteRect> rects = new List<SpriteRect>(cols * rows);
        int idx = 0;
        for (int row = 0; row < rows; row++)
        {
            // Hàng 0 ở trên cùng (y = (rows - 1 - row) * CellSize) theo trục ảnh Unity
            float y = (rows - 1 - row) * CellSize;
            for (int col = 0; col < cols; col++)
            {
                float x = col * CellSize;
                rects.Add(new SpriteRect
                {
                    name = $"Sword_{idx}",
                    rect = new Rect(x, y, CellSize, CellSize),
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    spriteID = GUID.Generate()
                });
                idx++;
            }
        }

        dataProvider.SetSpriteRects(rects.ToArray());
        dataProvider.Apply();
        importer.SaveAndReimport();

        Debug.Log($"[MineSwordSetupBuilder] Đã cắt lại '{AlexSwordSheetPath}' theo lưới {CellSize}x{CellSize} ({cols} cột x {rows} hàng = {rects.Count} frames).");
        return true;
    }

    private static void BuildSwordClipsAndWireController()
    {
        Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(AlexSwordSheetPath);
        Dictionary<string, Sprite> spriteByName = new Dictionary<string, Sprite>();
        for (int i = 0; i < allAssets.Length; i++)
        {
            if (allAssets[i] is Sprite s)
            {
                spriteByName[s.name] = s;
            }
        }

        // Lưới 10x3: Hàng 0 (0..9) = Down, Hàng 1 (10..19) = Up, Hàng 2 (20..29) = Right (Left dùng FlipX)
        Sprite[] downFrames = CollectRange(spriteByName, 0, 10);
        Sprite[] upFrames = CollectRange(spriteByName, 10, 10);
        Sprite[] rightFrames = CollectRange(spriteByName, 20, 10);

        if (downFrames.Length == 0 || upFrames.Length == 0 || rightFrames.Length == 0)
        {
            Debug.LogError("[MineSwordSetupBuilder] Thiếu sprite frames sau khi cắt Alex/Sword.png!");
            return;
        }

        AnimationClip clipDown = CreateOrUpdateSwordClip(PlayerAnimFolder + "/Sword_Down.anim", downFrames, flipX: false);
        AnimationClip clipUp = CreateOrUpdateSwordClip(PlayerAnimFolder + "/Sword_Up.anim", upFrames, flipX: false);
        AnimationClip clipRight = CreateOrUpdateSwordClip(PlayerAnimFolder + "/Sword_Right.anim", rightFrames, flipX: false);
        AnimationClip clipLeft = CreateOrUpdateSwordClip(PlayerAnimFolder + "/Sword_Left.anim", rightFrames, flipX: true);

        WireIntoPlayerController(clipDown, clipUp, clipRight, clipLeft);
    }

    private static Sprite[] CollectRange(Dictionary<string, Sprite> map, int startIndex, int count)
    {
        List<Sprite> list = new List<Sprite>(count);
        for (int i = 0; i < count; i++)
        {
            if (map.TryGetValue($"Sword_{startIndex + i}", out Sprite s) && s != null)
            {
                list.Add(s);
            }
        }
        return list.ToArray();
    }

    private static AnimationClip CreateOrUpdateSwordClip(string assetPath, Sprite[] frames, bool flipX)
    {
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
        if (clip == null)
        {
            clip = new AnimationClip();
            AssetDatabase.CreateAsset(clip, assetPath);
        }

        clip.frameRate = SwordClipSampleRate;

        // 1. Sprite keyframes
        EditorCurveBinding spriteBinding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
        ObjectReferenceKeyframe[] keyframes = new ObjectReferenceKeyframe[frames.Length];
        for (int i = 0; i < frames.Length; i++)
        {
            keyframes[i] = new ObjectReferenceKeyframe
            {
                time = i / SwordClipSampleRate,
                value = frames[i]
            };
        }
        AnimationUtility.SetObjectReferenceCurve(clip, spriteBinding, keyframes);

        // 2. FlipX constant curve (giống Pickaxe_Left / Idle_Left)
        EditorCurveBinding flipBinding = EditorCurveBinding.FloatCurve(string.Empty, typeof(SpriteRenderer), "m_FlipX");
        AnimationCurve flipCurve = new AnimationCurve(new Keyframe(0f, flipX ? 1f : 0f, float.PositiveInfinity, float.PositiveInfinity));
        AnimationUtility.SetEditorCurve(clip, flipBinding, flipCurve);

        // 3. Tắt LoopTime
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(clip, settings);

        // 4. AnimationEvent OnCompleteSword ở frame cuối (đồng bộ với OnCompletePickaxe)
        float endEventTime = Mathf.Max(0.05f, (frames.Length - 1) / SwordClipSampleRate);
        AnimationEvent completeEvent = new AnimationEvent
        {
            time = endEventTime,
            functionName = "OnCompleteSword"
        };
        AnimationUtility.SetAnimationEvents(clip, new[] { completeEvent });

        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static void WireIntoPlayerController(
        AnimationClip clipDown,
        AnimationClip clipUp,
        AnimationClip clipRight,
        AnimationClip clipLeft)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(PlayerControllerPath);
        if (controller == null)
        {
            Debug.LogError($"[MineSwordSetupBuilder] Không tìm thấy AnimatorController tại '{PlayerControllerPath}'.");
            return;
        }

        EnsureParameter(controller, "UseSword", AnimatorControllerParameterType.Trigger, 0f);
        EnsureParameter(controller, "SwordSpeed", AnimatorControllerParameterType.Float, 1f);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;

        AnimatorState idleState = FindStateByName(sm, "idle");
        AnimatorState runState = FindStateByName(sm, "Run");
        AnimatorState swordState = FindStateByName(sm, "Sword");

        if (swordState == null)
        {
            swordState = sm.AddState("Sword", new Vector3(480f, 180f, 0f));
        }

        // Tạo hoặc cập nhật BlendTree 2D Simple Directional (MoveX, MoveY)
        BlendTree blendTree = swordState.motion as BlendTree;
        if (blendTree == null)
        {
            blendTree = new BlendTree
            {
                name = "SwordBlendTree",
                blendType = BlendTreeType.SimpleDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(blendTree, controller);
            swordState.motion = blendTree;
        }
        else
        {
            blendTree.blendType = BlendTreeType.SimpleDirectional2D;
            blendTree.blendParameter = "MoveX";
            blendTree.blendParameterY = "MoveY";
            blendTree.useAutomaticThresholds = false;
            while (blendTree.children.Length > 0)
            {
                blendTree.RemoveChild(0);
            }
        }

        blendTree.AddChild(clipDown, new Vector2(0f, -1f));
        blendTree.AddChild(clipUp, new Vector2(0f, 1f));
        blendTree.AddChild(clipRight, new Vector2(1f, 0f));
        blendTree.AddChild(clipLeft, new Vector2(-1f, 0f));

        swordState.speed = 1f;
        swordState.speedParameterActive = true;
        swordState.speedParameter = "SwordSpeed";

        if (idleState != null)
        {
            EnsureTriggerTransition(idleState, swordState, "UseSword");
            EnsureExitTransition(swordState, idleState);
        }

        if (runState != null)
        {
            EnsureTriggerTransition(runState, swordState, "UseSword");
        }

        EditorUtility.SetDirty(blendTree);
        EditorUtility.SetDirty(swordState);
        EditorUtility.SetDirty(controller);
    }

    private static int BuildAndLinkAllSwordWeaponData()
    {
        int updated = 0;

        for (int i = 0; i < AllSwordSpecs.Length; i++)
        {
            SwordSpec spec = AllSwordSpecs[i];
            string wdPath = $"{WeaponDataFolder}/{spec.WeaponDataAssetName}";

            WeaponData wd = AssetDatabase.LoadAssetAtPath<WeaponData>(wdPath);
            if (wd == null)
            {
                wd = ScriptableObject.CreateInstance<WeaponData>();
                AssetDatabase.CreateAsset(wd, wdPath);
            }

            string itemPath = $"{SwordItemsFolder}/{spec.ItemAssetFileName}";
            ItemData swordItem = AssetDatabase.LoadAssetAtPath<ItemData>(itemPath);
            if (swordItem == null)
            {
                Debug.LogWarning($"[MineSwordSetupBuilder] Không tìm thấy ItemData '{itemPath}'.");
            }

            string resolvedWeaponName = swordItem != null && !string.IsNullOrWhiteSpace(swordItem.ItemName)
                ? swordItem.ItemName
                : Path.GetFileNameWithoutExtension(spec.ItemAssetFileName);

            SerializedObject wdSo = new SerializedObject(wd);
            wdSo.FindProperty("weaponName").stringValue = resolvedWeaponName;
            wdSo.FindProperty("itemData").objectReferenceValue = swordItem;
            wdSo.FindProperty("damage").intValue = spec.Damage;
            wdSo.FindProperty("attackCooldown").floatValue = spec.Cooldown;
            wdSo.FindProperty("attackRange").floatValue = spec.Range;
            wdSo.FindProperty("hitboxSize").vector2Value = spec.HitboxSize;
            wdSo.FindProperty("knockbackForce").floatValue = spec.Knockback;
            wdSo.FindProperty("critChance").floatValue = spec.CritChance;
            wdSo.FindProperty("critMultiplier").floatValue = spec.CritMultiplier;
            wdSo.FindProperty("staminaCost").floatValue = 0f;
            wdSo.FindProperty("animationSpeed").floatValue = spec.AnimSpeed;
            wdSo.FindProperty("slashColor").colorValue = spec.SlashColor;
            wdSo.FindProperty("slashScale").floatValue = spec.SlashScale;
            wdSo.FindProperty("bonusNote").stringValue = spec.BonusNote;
            wdSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(wd);

            if (swordItem == null) continue;

            SerializedObject itemSo = new SerializedObject(swordItem);
            itemSo.FindProperty("weaponData").objectReferenceValue = wd;
            itemSo.FindProperty("animationTrigger").stringValue = "UseSword";
            itemSo.FindProperty("description").stringValue = spec.Description;
            itemSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(swordItem);
            updated++;
        }

        return updated;
    }

    private static int ValidateSwordTwoWayLinks()
    {
        int passCount = 0;

        for (int i = 0; i < AllSwordSpecs.Length; i++)
        {
            SwordSpec spec = AllSwordSpecs[i];
            string wdPath = $"{WeaponDataFolder}/{spec.WeaponDataAssetName}";
            WeaponData wd = AssetDatabase.LoadAssetAtPath<WeaponData>(wdPath);

            if (wd == null)
            {
                Debug.LogError($"[SwordLinkValidator] FAIL: Thiếu '{wdPath}'.");
                continue;
            }

            if (wd.ItemData == null)
            {
                Debug.LogError($"[SwordLinkValidator] FAIL: '{wd.name}' chưa được gán ItemData.");
                continue;
            }

            if (wd.ItemData.WeaponData != wd)
            {
                Debug.LogError($"[SwordLinkValidator] FAIL: Lệch liên kết 2 chiều giữa '{wd.name}' và '{wd.ItemData.name}'.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(wd.WeaponName))
            {
                Debug.LogError($"[SwordLinkValidator] FAIL: '{wd.name}' đang trống WeaponName.");
                continue;
            }

            passCount++;
        }

        string color = passCount == AllSwordSpecs.Length ? "green" : "red";
        Debug.Log($"<color={color}>[SwordLinkValidator]</color> Kết quả kiểm định liên kết 2 chiều WeaponData <-> ItemData: {passCount}/{AllSwordSpecs.Length} PASS.");
        return passCount;
    }

    private static void EnsureParameter(
        AnimatorController controller,
        string paramName,
        AnimatorControllerParameterType type,
        float defaultFloat)
    {
        AnimatorControllerParameter[] existing = controller.parameters;
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i].name == paramName) return;
        }

        AnimatorControllerParameter param = new AnimatorControllerParameter
        {
            name = paramName,
            type = type,
            defaultFloat = defaultFloat
        };
        controller.AddParameter(param);
    }

    private static AnimatorState FindStateByName(AnimatorStateMachine sm, string stateName)
    {
        ChildAnimatorState[] states = sm.states;
        for (int i = 0; i < states.Length; i++)
        {
            if (states[i].state != null && states[i].state.name == stateName)
            {
                return states[i].state;
            }
        }
        return null;
    }

    private static void EnsureTriggerTransition(AnimatorState from, AnimatorState to, string triggerName)
    {
        AnimatorStateTransition[] transitions = from.transitions;
        for (int i = 0; i < transitions.Length; i++)
        {
            if (transitions[i].destinationState == to)
            {
                return;
            }
        }

        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = 0f;
        t.AddCondition(AnimatorConditionMode.If, 0f, triggerName);
    }

    private static void EnsureExitTransition(AnimatorState from, AnimatorState to)
    {
        AnimatorStateTransition[] transitions = from.transitions;
        for (int i = 0; i < transitions.Length; i++)
        {
            if (transitions[i].destinationState == to)
            {
                return;
            }
        }

        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = 1f;
        t.duration = 0f;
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
