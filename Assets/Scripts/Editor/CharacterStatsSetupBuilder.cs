using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// Công cụ Editor tự động khởi tạo toàn bộ Asset, liên kết Tool/Equipment, gắn Component lên Player,
// gỡ bỏ CharacterTopPanel khỏi InventoryScreen.prefab và dựng prefab độc lập CharacterScreen.prefab.
public static class CharacterStatsSetupBuilder
{
    private const string StatsDataFolder = "Assets/Data/Character/Stats";
    private const string StatDatabasePath = StatsDataFolder + "/StatDatabase.asset";
    private const string PlayerBaseStatsPath = StatsDataFolder + "/PlayerBaseStats.asset";
    private const string MiningToolsFolder = "Assets/Data/Mining/Tools";
    private const string EquipmentDataFolder = "Assets/Data/Character/Equipment";
    private const string InventoryPrefabPath = "Assets/Resources/Prefabs/UI/Screens/InventoryScreen.prefab";
    private const string CharacterPrefabPath = "Assets/Resources/Prefabs/UI/Screens/CharacterScreen.prefab";

    [MenuItem("Tools/Character Stats/Run Full Setup (All Steps)")]
    public static void RunFullSetup()
    {
        CreateCoreStatsAssets();
        CreateAndLinkMiningTools();
        ConfigurePhase3MiningIntegration();
        CreateAndLinkEquipmentData();
        AttachComponentsToPlayerInOpenScene();
        BuildCharacterScreenPrefab();
        SyncMainSceneForPhase5();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("<color=#80FF80>[CharacterStatsSetup] Đã hoàn tất toàn bộ cấu hình Character Stats System!</color>");
    }

    [MenuItem("Tools/Character Stats/2b. Configure Phase 3 (PickaxeSpeed Animator & Rock DropTables)")]
    public static void ConfigurePhase3MiningIntegration()
    {
        ConfigurePickaxeSpeedAnimatorParameter();
        ConfigureRockDropTableYieldFlags();
        AssetDatabase.SaveAssets();
    }

    private static void ConfigurePickaxeSpeedAnimatorParameter()
    {
        const string controllerPath = "Assets/Animation/Player/Player.controller";
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (controller == null)
        {
            Debug.LogWarning($"[CharacterStatsSetup] Không tìm thấy AnimatorController tại {controllerPath}.");
            return;
        }

        bool hasParam = false;
        AnimatorControllerParameter[] parameters = controller.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == "PickaxeSpeed" && parameters[i].type == AnimatorControllerParameterType.Float)
            {
                hasParam = true;
                break;
            }
        }

        if (!hasParam)
        {
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "PickaxeSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
        }

        int updatedStates = 0;
        AnimatorControllerLayer[] layers = controller.layers;
        for (int l = 0; l < layers.Length; l++)
        {
            AnimatorStateMachine sm = layers[l].stateMachine;
            if (sm == null) continue;
            ChildAnimatorState[] states = sm.states;
            for (int s = 0; s < states.Length; s++)
            {
                AnimatorState state = states[s].state;
                if (state != null && state.name.ToLowerInvariant().Contains("pickaxe"))
                {
                    state.speedParameterActive = true;
                    state.speedParameter = "PickaxeSpeed";
                    EditorUtility.SetDirty(state);
                    updatedStates++;
                }
            }
        }

        EditorUtility.SetDirty(controller);
        Debug.Log($"[CharacterStatsSetup] Đã cấu hình tham số Float 'PickaxeSpeed' (default 1) cho {updatedStates} state Pickaxe trong {controllerPath}.");
    }

    private static void ConfigureRockDropTableYieldFlags()
    {
        string[] guids = AssetDatabase.FindAssets("t:DropTable", new[] { "Assets/Data/DropTables/Rocks" });
        int tablesUpdated = 0;
        int entriesEnabled = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            DropTable table = AssetDatabase.LoadAssetAtPath<DropTable>(path);
            if (table == null) continue;

            SerializedObject so = new SerializedObject(table);
            SerializedProperty entriesProp = so.FindProperty("entries");
            if (entriesProp == null || !entriesProp.isArray) continue;

            bool changed = false;
            for (int e = 0; e < entriesProp.arraySize; e++)
            {
                SerializedProperty entry = entriesProp.GetArrayElementAtIndex(e);
                SerializedProperty dropChanceProp = entry.FindPropertyRelative("dropChance");
                SerializedProperty affectedByLuckProp = entry.FindPropertyRelative("affectedByLuck");
                SerializedProperty affectedByYieldProp = entry.FindPropertyRelative("affectedByYieldBonus");
                if (dropChanceProp == null || affectedByLuckProp == null || affectedByYieldProp == null) continue;

                // Chỉ bật MiningYieldBonus cho đá/quặng phổ thông (dropChance >= 0.7 và không phải mục hiếm chịu ảnh hưởng Luck)
                bool shouldAllowYieldBonus = dropChanceProp.floatValue >= 0.7f && !affectedByLuckProp.boolValue;
                if (affectedByYieldProp.boolValue != shouldAllowYieldBonus)
                {
                    affectedByYieldProp.boolValue = shouldAllowYieldBonus;
                    changed = true;
                }
                if (shouldAllowYieldBonus) entriesEnabled++;
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(table);
                tablesUpdated++;
            }
        }

        Debug.Log($"[CharacterStatsSetup] Đã cập nhật affectedByYieldBonus trên {tablesUpdated} bảng DropTable_Rock ({entriesEnabled} mục quặng/đá thường được hưởng MiningYieldBonus; đá quý giữ tắt).");
    }

    public static void RunFullSetupAndVerify()
    {
        RunFullSetup();
        CharacterStatsVerificationRunner.RunAllChecks();
    }

    [MenuItem("Tools/Character Stats/1. Create Core Stats Assets")]
    public static void CreateCoreStatsAssets()
    {
        EnsureFolder(StatsDataFolder);

        StatDatabase db = AssetDatabase.LoadAssetAtPath<StatDatabase>(StatDatabasePath);
        if (db == null)
        {
            db = ScriptableObject.CreateInstance<StatDatabase>();
            AssetDatabase.CreateAsset(db, StatDatabasePath);
        }
        db.SetDefinitions(StatDatabase.CreateDefaultDefinitions());
        EditorUtility.SetDirty(db);

        CharacterBaseStatsData baseStats = AssetDatabase.LoadAssetAtPath<CharacterBaseStatsData>(PlayerBaseStatsPath);
        if (baseStats == null)
        {
            baseStats = ScriptableObject.CreateInstance<CharacterBaseStatsData>();
            AssetDatabase.CreateAsset(baseStats, PlayerBaseStatsPath);
        }
        baseStats.SetBaseStats(CharacterBaseStatsData.CreateDefaultPlayerEntries());
        EditorUtility.SetDirty(baseStats);

        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterStatsSetup] Đã tạo/cập nhật {StatDatabasePath} và {PlayerBaseStatsPath}.");
    }

    [MenuItem("Tools/Character Stats/2. Create & Link MiningToolData Assets")]
    public static void CreateAndLinkMiningTools()
    {
        EnsureFolder(MiningToolsFolder);

        string[] guids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Data/InventoryItem/Tool" });
        int linkedCount = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null || item.ToolType != ToolType.Pickaxe) continue;

            ResolvePickaxeDefaults(item, out int tier, out int power, out float cooldown, out float staminaCost);

            string safeName = item.name.Replace(" ", "");
            string toolAssetPath = $"{MiningToolsFolder}/MiningToolData_{safeName}.asset";

            MiningToolData toolData = AssetDatabase.LoadAssetAtPath<MiningToolData>(toolAssetPath);
            if (toolData == null)
            {
                toolData = ScriptableObject.CreateInstance<MiningToolData>();
                AssetDatabase.CreateAsset(toolData, toolAssetPath);
            }

            toolData.Configure(
                string.IsNullOrWhiteSpace(item.ItemName) ? item.name : item.ItemName,
                item,
                tier,
                power,
                cooldown,
                staminaCost,
                1.85f,
                1.0f);
            EditorUtility.SetDirty(toolData);

            SerializedObject itemSO = new SerializedObject(item);
            SerializedProperty prop = itemSO.FindProperty("miningToolData");
            if (prop != null)
            {
                prop.objectReferenceValue = toolData;
                itemSO.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(item);
                linkedCount++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterStatsSetup] Đã tạo và liên kết {linkedCount} MiningToolData cho bộ Pickaxe.");
    }

    [MenuItem("Tools/Character Stats/3. Create & Link EquipmentData Assets (6-Slot)")]
    public static void CreateAndLinkEquipmentData()
    {
        EnsureFolder(EquipmentDataFolder);

        string[] guids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/Data/InventoryItem/Equipment" });
        int linkedCount = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null) continue;

            if (!TryBuildDefaultEquipmentConfig(item, out EquipmentCategory category, out List<StatModifierData> modifiers))
            {
                // Bỏ qua các item ngoài 6 slot giai đoạn đầu (như Leggings, Gloves)
                continue;
            }

            string categoryFolder = $"{EquipmentDataFolder}/{category}";
            EnsureFolder(categoryFolder);

            string safeName = item.name.Replace(" ", "");
            string eqAssetPath = $"{categoryFolder}/EquipmentData_{safeName}.asset";

            EquipmentData eqData = AssetDatabase.LoadAssetAtPath<EquipmentData>(eqAssetPath);
            if (eqData == null)
            {
                eqData = ScriptableObject.CreateInstance<EquipmentData>();
                AssetDatabase.CreateAsset(eqData, eqAssetPath);
            }

            eqData.Configure(item, category, modifiers);
            EditorUtility.SetDirty(eqData);

            SerializedObject itemSO = new SerializedObject(item);
            SerializedProperty prop = itemSO.FindProperty("equipmentData");
            if (prop != null)
            {
                prop.objectReferenceValue = eqData;
                itemSO.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(item);
                linkedCount++;
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterStatsSetup] Đã tạo và liên kết {linkedCount} EquipmentData (thuộc 6 slot: Head, Body, Boots, Ring, Accessory).");
    }

    [MenuItem("Tools/Character Stats/Debug: Give Sample 6-Slot Equipment (Play Mode)")]
    public static void GiveSampleEquipmentInPlayMode()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[CharacterStatsSetup] Hãy vào Play Mode trước khi gọi lệnh nhận bộ 6 trang bị mẫu!");
            return;
        }

        if (Inventory.Instance == null)
        {
            Debug.LogWarning("[CharacterStatsSetup] Không tìm thấy Inventory.Instance trong Play Mode.");
            return;
        }

        string[] samplePaths =
        {
            "Assets/Data/InventoryItem/Equipment/Copper Helmet.asset",
            "Assets/Data/InventoryItem/Equipment/Iron Chestplate.asset",
            "Assets/Data/InventoryItem/Equipment/Iron Boots.asset",
            "Assets/Data/InventoryItem/Equipment/Ring of Life.asset",
            "Assets/Data/InventoryItem/Equipment/Ring of Power.asset",
            "Assets/Data/InventoryItem/Equipment/Amulet of Speed.asset"
        };

        int added = 0;
        for (int i = 0; i < samplePaths.Length; i++)
        {
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(samplePaths[i]);
            if (item != null && Inventory.Instance.TryAddItem(item, 1))
            {
                added++;
            }
        }

        Debug.Log($"<color=#80FF80>[CharacterStatsSetup] Đã thêm {added}/6 trang bị mẫu vào túi đồ! Nhấn Esc hoặc Tab để mặc thử.</color>");
    }

    [MenuItem("Tools/Character Stats/4. Attach Components To Player In Open Scene")]
    public static void AttachComponentsToPlayerInOpenScene()
    {
        PlayerMovement player = Object.FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        bool openedMainScene = false;
        if (player == null && File.Exists("Assets/Scenes/Main.unity"))
        {
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Single);
            openedMainScene = true;
            player = Object.FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        }

        if (player == null)
        {
            Debug.LogWarning("[CharacterStatsSetup] Không tìm thấy PlayerMovement trong Scene đang mở (hãy mở Main.unity trước).");
            return;
        }

        CreateCoreStatsAssets();
        StatDatabase db = AssetDatabase.LoadAssetAtPath<StatDatabase>(StatDatabasePath);
        CharacterBaseStatsData baseStats = AssetDatabase.LoadAssetAtPath<CharacterBaseStatsData>(PlayerBaseStatsPath);

        GameObject playerObj = player.gameObject;
        CharacterStats stats = EnsureComponent<CharacterStats>(playerObj);
        PlayerHealth health = EnsureComponent<PlayerHealth>(playerObj);
        PlayerStamina stamina = EnsureComponent<PlayerStamina>(playerObj);
        EquipmentSystem equipment = EnsureComponent<EquipmentSystem>(playerObj);
        EquipmentStatProvider equipProvider = EnsureComponent<EquipmentStatProvider>(playerObj);
        SkillProgressionSystem skills = EnsureComponent<SkillProgressionSystem>(playerObj);
        SkillStatProvider skillProvider = EnsureComponent<SkillStatProvider>(playerObj);
        ItemCollector collector = EnsureComponent<ItemCollector>(playerObj);

        AssignSerializedReference(stats, "statDatabase", db);
        AssignSerializedReference(stats, "baseStatsData", baseStats);
        AssignSerializedReference(health, "characterStats", stats);
        AssignSerializedReference(stamina, "characterStats", stats);
        AssignSerializedReference(player, "characterStats", stats);
        AssignSerializedReference(collector, "characterStats", stats);
        AssignSerializedReference(equipProvider, "characterStats", stats);
        AssignSerializedReference(equipProvider, "equipmentSystem", equipment);
        AssignSerializedReference(skillProvider, "characterStats", stats);
        AssignSerializedReference(skillProvider, "skillSystem", skills);

        EditorUtility.SetDirty(playerObj);
        EditorSceneManager.MarkSceneDirty(playerObj.scene);
        if (openedMainScene)
        {
            EditorSceneManager.SaveScene(playerObj.scene);
        }
        Debug.Log($"[CharacterStatsSetup] Đã gắn và liên kết đầy đủ CharacterStats, PlayerHealth, EquipmentSystem (6 slot), SkillProgression lên '{playerObj.name}'.");
    }

    [MenuItem("Tools/Character Stats/5. Build Standalone CharacterScreen Prefab & Clean InventoryScreen")]
    public static void BuildCharacterScreenPrefab()
    {
        float panelWidth = 760f;
        float panelHeight = 236f;
        float topY = 176f;

        // 1. Làm sạch InventoryScreen.prefab (gỡ bỏ CharacterTopPanel nếu còn) và đọc kích thước BagContainer để căn thẳng hàng
        if (File.Exists(InventoryPrefabPath))
        {
            GameObject invRoot = PrefabUtility.LoadPrefabContents(InventoryPrefabPath);
            try
            {
                Transform bagContainer = invRoot.transform.Find("BagContainer");
                if (bagContainer != null && bagContainer is RectTransform bagRect)
                {
                    panelWidth = Mathf.Max(680f, bagRect.sizeDelta.x);
                    topY = bagRect.anchoredPosition.y + (bagRect.sizeDelta.y * 0.5f) + (panelHeight * 0.5f) + 8f;
                }

                bool inventoryModified = false;
                Transform existingPanel = invRoot.transform.Find("CharacterTopPanel");
                if (existingPanel != null)
                {
                    Object.DestroyImmediate(existingPanel.gameObject);
                    inventoryModified = true;
                }

                CharacterInventoryPanel[] strayPanels = invRoot.GetComponentsInChildren<CharacterInventoryPanel>(true);
                for (int i = 0; i < strayPanels.Length; i++)
                {
                    if (strayPanels[i] != null)
                    {
                        Object.DestroyImmediate(strayPanels[i].gameObject);
                        inventoryModified = true;
                    }
                }

                if (inventoryModified)
                {
                    PrefabUtility.SaveAsPrefabAsset(invRoot, InventoryPrefabPath);
                    Debug.Log($"[CharacterStatsSetup] Đã gỡ CharacterTopPanel khỏi {InventoryPrefabPath} (chỉ giữ lại BagContainer).");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(invRoot);
            }
        }
        else
        {
            Debug.LogWarning($"[CharacterStatsSetup] Không tìm thấy {InventoryPrefabPath}, sẽ dùng tọa độ mặc định cho CharacterScreen.prefab.");
        }

        // 2. Tạo prefab độc lập CharacterScreen.prefab trong Resources/Prefabs/UI/Screens
        EnsureFolder("Assets/Resources/Prefabs/UI/Screens");

        GameObject screenRoot = new GameObject(
            "CharacterScreen",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(GraphicRaycaster),
            typeof(CanvasGroup),
            typeof(CharacterScreen));

        try
        {
            RectTransform rootRect = screenRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.pivot = new Vector2(0.5f, 0.5f);

            Canvas rootCanvas = screenRoot.GetComponent<Canvas>();
            rootCanvas.overrideSorting = true;
            rootCanvas.sortingOrder = 1;

            CanvasGroup rootGroup = screenRoot.GetComponent<CanvasGroup>();
            rootGroup.alpha = 1f;
            rootGroup.interactable = true;
            rootGroup.blocksRaycasts = true;

            // Tạo Panel phía trên vị trí BagContainer (không gắn Image lên screenRoot để không chặn click xuống túi đồ)
            GameObject panelObj = new GameObject("CharacterTopPanel", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(CharacterInventoryPanel));
            panelObj.transform.SetParent(screenRoot.transform, false);

            RectTransform panelRect = panelObj.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);
            panelRect.anchoredPosition = new Vector2(0f, topY);

            Image panelBg = panelObj.GetComponent<Image>();
            panelBg.color = new Color(0.14f, 0.11f, 0.08f, 0.94f);

            VerticalLayoutGroup panelLayout = panelObj.GetComponent<VerticalLayoutGroup>();
            panelLayout.padding = new RectOffset(10, 10, 8, 8);
            panelLayout.spacing = 6f;
            panelLayout.childControlWidth = true;
            panelLayout.childControlHeight = true;
            panelLayout.childForceExpandWidth = true;
            panelLayout.childForceExpandHeight = false;

            // 1. Thanh Tab Header
            GameObject tabBar = new GameObject("TopTabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            tabBar.transform.SetParent(panelObj.transform, false);
            LayoutElement tabBarLe = tabBar.GetComponent<LayoutElement>();
            tabBarLe.preferredHeight = 30f;
            tabBarLe.minHeight = 30f;
            HorizontalLayoutGroup tabBarLayout = tabBar.GetComponent<HorizontalLayoutGroup>();
            tabBarLayout.spacing = 6f;
            tabBarLayout.childControlWidth = true;
            tabBarLayout.childControlHeight = true;
            tabBarLayout.childForceExpandWidth = true;
            tabBarLayout.childForceExpandHeight = true;

            Button eqTabBtn = CreateTabButton(tabBar.transform, "Tab_Equipment", "Trang bị (6 ô) & Tóm tắt", out Image eqTabImg);
            Button stTabBtn = CreateTabButton(tabBar.transform, "Tab_Stats", "Chi tiết chỉ số nhân vật", out Image stTabImg);

            // 2. Nội dung Tab Trang bị (Trái: 6 EquipmentSlotUI | Phải: Tóm tắt chỉ số)
            GameObject eqContent = new GameObject("EquipmentTabContent", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            eqContent.transform.SetParent(panelObj.transform, false);
            LayoutElement eqContentLe = eqContent.GetComponent<LayoutElement>();
            eqContentLe.preferredHeight = 180f;
            eqContentLe.flexibleHeight = 1f;
            HorizontalLayoutGroup eqContentLayout = eqContent.GetComponent<HorizontalLayoutGroup>();
            eqContentLayout.spacing = 12f;
            eqContentLayout.childControlWidth = true;
            eqContentLayout.childControlHeight = true;
            eqContentLayout.childForceExpandWidth = false;
            eqContentLayout.childForceExpandHeight = true;

            // Cột trái: Grid 3x2 chứa đúng 6 ô trang bị
            GameObject slotsPanel = new GameObject("EquipmentSlotsGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            slotsPanel.transform.SetParent(eqContent.transform, false);
            LayoutElement slotsLe = slotsPanel.GetComponent<LayoutElement>();
            slotsLe.preferredWidth = 230f;
            slotsLe.minWidth = 230f;
            GridLayoutGroup slotsGrid = slotsPanel.GetComponent<GridLayoutGroup>();
            slotsGrid.cellSize = new Vector2(68f, 68f);
            slotsGrid.spacing = new Vector2(8f, 8f);
            slotsGrid.padding = new RectOffset(4, 4, 16, 4);
            slotsGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            slotsGrid.constraintCount = 3;

            List<EquipmentSlotUI> createdSlots = new List<EquipmentSlotUI>();
            for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
            {
                EquipmentSlotUI slotUI = CreateEquipmentSlot(slotsPanel.transform, EquipmentSlotRules.AllSlots[i]);
                createdSlots.Add(slotUI);
            }

            // Cột phải: Tóm tắt HP/Stamina, Vũ khí + DPS, và Grid 2x4 chỉ số nhanh
            GameObject summaryPanel = new GameObject("QuickSummaryPanel", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            summaryPanel.transform.SetParent(eqContent.transform, false);
            LayoutElement summaryLe = summaryPanel.GetComponent<LayoutElement>();
            summaryLe.flexibleWidth = 1f;
            VerticalLayoutGroup summaryLayout = summaryPanel.GetComponent<VerticalLayoutGroup>();
            summaryLayout.spacing = 4f;
            summaryLayout.childControlWidth = true;
            summaryLayout.childControlHeight = true;
            summaryLayout.childForceExpandWidth = true;
            summaryLayout.childForceExpandHeight = false;

            TMP_Text resourceSummaryText = CreateHeaderText(summaryPanel.transform, "ResourceSummaryText", "HP: 100/100   |   Thể lực: 270/270", 14f, 22f);
            TMP_Text weaponSummaryText = CreateHeaderText(summaryPanel.transform, "WeaponSummaryText", "Đang cầm: Tay không  •  DPS: 0.0", 13f, 20f);

            GameObject quickGridObj = new GameObject("QuickStatsGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(LayoutElement));
            quickGridObj.transform.SetParent(summaryPanel.transform, false);
            LayoutElement quickGridLe = quickGridObj.GetComponent<LayoutElement>();
            quickGridLe.flexibleHeight = 1f;
            GridLayoutGroup quickGrid = quickGridObj.GetComponent<GridLayoutGroup>();
            quickGrid.cellSize = new Vector2(215f, 26f);
            quickGrid.spacing = new Vector2(8f, 4f);
            quickGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            quickGrid.constraintCount = 2;

            // 3. Nội dung Tab Chi tiết chỉ số (ScrollRect 2 cột)
            GameObject statsContent = new GameObject("StatsDetailTabContent", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(Mask), typeof(LayoutElement));
            statsContent.transform.SetParent(panelObj.transform, false);
            LayoutElement statsContentLe = statsContent.GetComponent<LayoutElement>();
            statsContentLe.preferredHeight = 180f;
            statsContentLe.flexibleHeight = 1f;
            Image maskImg = statsContent.GetComponent<Image>();
            maskImg.color = new Color(0.08f, 0.06f, 0.05f, 0.65f);
            statsContent.GetComponent<Mask>().showMaskGraphic = true;

            GameObject detailContainerObj = new GameObject("DetailStatsGrid", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            detailContainerObj.transform.SetParent(statsContent.transform, false);
            RectTransform detailRect = detailContainerObj.GetComponent<RectTransform>();
            detailRect.anchorMin = new Vector2(0f, 1f);
            detailRect.anchorMax = new Vector2(1f, 1f);
            detailRect.pivot = new Vector2(0.5f, 1f);
            detailRect.anchoredPosition = Vector2.zero;
            detailRect.sizeDelta = new Vector2(0f, 0f);

            GridLayoutGroup detailGrid = detailContainerObj.GetComponent<GridLayoutGroup>();
            detailGrid.cellSize = new Vector2(330f, 26f);
            detailGrid.spacing = new Vector2(8f, 4f);
            detailGrid.padding = new RectOffset(6, 6, 6, 6);
            detailGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            detailGrid.constraintCount = 2;

            ContentSizeFitter fitter = detailContainerObj.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = statsContent.GetComponent<ScrollRect>();
            scroll.content = detailRect;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.scrollSensitivity = 25f;

            statsContent.SetActive(false);

            CharacterInventoryPanel panelComponent = panelObj.GetComponent<CharacterInventoryPanel>();
            panelComponent.ConfigureReferences(
                eqTabBtn,
                stTabBtn,
                eqTabImg,
                stTabImg,
                eqContent,
                statsContent,
                createdSlots,
                resourceSummaryText,
                weaponSummaryText,
                quickGridObj.transform,
                detailContainerObj.transform);

            CharacterScreen characterScreen = screenRoot.GetComponent<CharacterScreen>();
            characterScreen.keepCached = true;
            characterScreen.ConfigureReferences(panelObj, panelComponent);

            SetLayerRecursively(screenRoot, LayerMask.NameToLayer("UI"));

            PrefabUtility.SaveAsPrefabAsset(screenRoot, CharacterPrefabPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"<color=#80FF80>[CharacterStatsSetup] Đã xuất prefab độc lập {CharacterPrefabPath} và tách sạch khỏi {InventoryPrefabPath}.</color>");
        }
        finally
        {
            Object.DestroyImmediate(screenRoot);
        }
    }

    public static void BuildCharacterScreenPrefabAndVerify()
    {
        BuildCharacterScreenPrefab();
        CharacterStatsVerificationRunner.RunAllChecks();
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        if (obj == null || layer < 0) return;
        obj.layer = layer;
        Transform t = obj.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            SetLayerRecursively(t.GetChild(i).gameObject, layer);
        }
    }

    [MenuItem("Tools/Character Stats/5b. Sync Main Scene For Phase 5 (Remove Legacy BagInventory & Sync ItemDatabase)")]
    public static void SyncMainSceneForPhase5()
    {
        const string mainScenePath = "Assets/Scenes/Main.unity";
        if (!File.Exists(mainScenePath))
        {
            Debug.LogWarning($"[CharacterStatsSetup] Không tìm thấy {mainScenePath}.");
            return;
        }

        UnityEngine.SceneManagement.Scene activeScene = EditorSceneManager.GetActiveScene();
        bool needOpenMain = activeScene.path != mainScenePath;
        if (needOpenMain)
        {
            activeScene = EditorSceneManager.OpenScene(mainScenePath, OpenSceneMode.Single);
        }

        int removedLegacyBags = 0;
        InventoryUI[] sceneInventoryUIs = Object.FindObjectsByType<InventoryUI>(FindObjectsInactive.Include);
        for (int i = 0; i < sceneInventoryUIs.Length; i++)
        {
            InventoryUI ui = sceneInventoryUIs[i];
            if (ui == null) continue;

            // Gỡ bỏ BagInventory tĩnh cũ trong Main.unity để UIManager luôn load thống nhất InventoryScreen.prefab
            if (ui.gameObject.name == "BagInventory" || (ui.gameObject.name.Contains("Bag") && !ui.gameObject.name.Contains("Crafting")))
            {
                Debug.Log($"[CharacterStatsSetup] Gỡ bỏ InventoryUI cũ '{ui.gameObject.name}' khỏi Main.unity để dùng thống nhất InventoryScreen.prefab.");
                Object.DestroyImmediate(ui.gameObject);
                removedLegacyBags++;
            }
        }

        // Gỡ bỏ ChestUI tĩnh cũ trong Main.unity (bị lệch tọa độ x=11.78, rộng 720) để UIManager luôn load ChestScreen.prefab
        ChestUI[] sceneChestUIs = Object.FindObjectsByType<ChestUI>(FindObjectsInactive.Include);
        for (int i = 0; i < sceneChestUIs.Length; i++)
        {
            ChestUI chestUI = sceneChestUIs[i];
            if (chestUI != null && chestUI.gameObject.name == "ChestUI")
            {
                Debug.Log($"[CharacterStatsSetup] Gỡ bỏ ChestUI tĩnh cũ '{chestUI.gameObject.name}' khỏi Main.unity để dùng thống nhất ChestScreen.prefab.");
                Object.DestroyImmediate(chestUI.gameObject);
            }
        }

        // Xóa tham chiếu inventoryUI cũ trên Player Inventory để tránh trỏ nhầm đối tượng đã gỡ
        Inventory[] inventories = Object.FindObjectsByType<Inventory>(FindObjectsInactive.Include);
        for (int i = 0; i < inventories.Length; i++)
        {
            Inventory inv = inventories[i];
            if (inv == null || !inv.IsPlayerInventory) continue;
            AssignSerializedReference(inv, "inventoryUI", null);
        }

        // Đồng bộ đầy đủ toàn bộ ItemData (gồm toàn bộ Equipment 6 slot) vào ItemDatabase trong Main.unity để Save/Load không trả về null
        int syncedItemCount = 0;
        ItemDatabase itemDb = Object.FindAnyObjectByType<ItemDatabase>(FindObjectsInactive.Include);
        if (itemDb != null)
        {
            string[] guids = AssetDatabase.FindAssets("t:ItemData");
            List<ItemData> allItems = new List<ItemData>(guids.Length);
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item != null)
                {
                    allItems.Add(item);
                }
            }

            itemDb.itemDatabase = allItems;
            EditorUtility.SetDirty(itemDb);
            syncedItemCount = allItems.Count;
        }

        EditorSceneManager.MarkSceneDirty(activeScene);
        EditorSceneManager.SaveScene(activeScene);
        Debug.Log($"[CharacterStatsSetup] Hoàn tất Phase 5 Main.unity sync: đã gỡ {removedLegacyBags} BagInventory cũ, đồng bộ {syncedItemCount} ItemData vào ItemDatabase.");
    }

    private static Button CreateTabButton(Transform parent, string name, string title, out Image bg)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        obj.transform.SetParent(parent, false);
        bg = obj.GetComponent<Image>();
        bg.color = new Color(0.24f, 0.19f, 0.14f, 0.95f);

        GameObject txtObj = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtObj.transform.SetParent(obj.transform, false);
        RectTransform txtRect = txtObj.GetComponent<RectTransform>();
        txtRect.anchorMin = Vector2.zero;
        txtRect.anchorMax = Vector2.one;
        txtRect.offsetMin = Vector2.zero;
        txtRect.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = txtObj.GetComponent<TextMeshProUGUI>();
        tmp.text = title;
        tmp.fontSize = 13f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;

        return obj.GetComponent<Button>();
    }

    private static EquipmentSlotUI CreateEquipmentSlot(Transform parent, EquipmentSlotType slotType)
    {
        GameObject slotObj = new GameObject($"EquipSlot_{slotType}", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(ItemTooltipTrigger), typeof(EquipmentSlotUI));
        slotObj.transform.SetParent(parent, false);

        Image bg = slotObj.GetComponent<Image>();
        bg.color = new Color(0.22f, 0.18f, 0.14f, 0.95f);

        GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        iconObj.transform.SetParent(slotObj.transform, false);
        RectTransform iconRect = iconObj.GetComponent<RectTransform>();
        iconRect.anchorMin = new Vector2(0.12f, 0.12f);
        iconRect.anchorMax = new Vector2(0.88f, 0.88f);
        iconRect.offsetMin = Vector2.zero;
        iconRect.offsetMax = Vector2.zero;

        Image iconImg = iconObj.GetComponent<Image>();
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;
        iconImg.enabled = false;

        GameObject labelObj = new GameObject("SlotLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObj.transform.SetParent(slotObj.transform, false);
        RectTransform labelRect = labelObj.GetComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(2f, 2f);
        labelRect.offsetMax = new Vector2(-2f, -2f);

        TextMeshProUGUI labelTmp = labelObj.GetComponent<TextMeshProUGUI>();
        labelTmp.text = EquipmentSlotRules.GetDisplayName(slotType);
        labelTmp.fontSize = 11f;
        labelTmp.alignment = TextAlignmentOptions.Center;
        labelTmp.color = new Color(0.75f, 0.70f, 0.62f, 0.85f);
        labelTmp.raycastTarget = false;

        EquipmentSlotUI slotUI = slotObj.GetComponent<EquipmentSlotUI>();
        slotUI.Configure(slotType, bg, iconImg, labelTmp, slotObj.GetComponent<CanvasGroup>(), slotObj.GetComponent<ItemTooltipTrigger>());
        return slotUI;
    }

    private static TMP_Text CreateHeaderText(Transform parent, string name, string defaultText, float fontSize, float height)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        obj.transform.SetParent(parent, false);
        LayoutElement le = obj.GetComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;

        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();
        tmp.text = defaultText;
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void ResolvePickaxeDefaults(ItemData item, out int tier, out int power, out float cooldown, out float stamina)
    {
        string key = $"{item.ItemID} {item.ItemName} {item.name}".ToLowerInvariant();
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson"))
        {
            tier = 5; power = 6; cooldown = 0.30f; stamina = 3f;
        }
        else if (key.Contains("platinum") || key.Contains("fairy") || key.Contains("frost"))
        {
            tier = 4; power = 5; cooldown = 0.34f; stamina = 3.2f;
        }
        else if (key.Contains("gold"))
        {
            tier = 3; power = 4; cooldown = 0.38f; stamina = 3.5f;
        }
        else if (key.Contains("iron"))
        {
            tier = 3; power = 3; cooldown = 0.40f; stamina = 3.8f;
        }
        else if (key.Contains("copper"))
        {
            tier = 2; power = 2; cooldown = 0.42f; stamina = 4f;
        }
        else
        {
            tier = 1; power = 1; cooldown = 0.45f; stamina = 4f;
        }
    }

    private static bool TryBuildDefaultEquipmentConfig(ItemData item, out EquipmentCategory category, out List<StatModifierData> mods)
    {
        category = EquipmentCategory.Accessory;
        mods = new List<StatModifierData>();

        string key = $"{item.ItemID} {item.ItemName} {item.name}".ToLowerInvariant();

        // Bỏ qua quần (leggings) và găng tay (gloves/gauntlets) vì bản đầu chốt 6 slot
        if (key.Contains("legging") || key.Contains("glove") || key.Contains("gauntlet"))
        {
            return false;
        }

        int materialTier = ResolveMaterialTier(key);

        if (key.Contains("ring"))
        {
            category = EquipmentCategory.Ring;
            if (key.Contains("life"))
            {
                mods.Add(new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 20f));
                mods.Add(new StatModifierData(StatType.HealingMultiplier, StatModifierType.PercentAdd, 0.10f));
            }
            else if (key.Contains("power"))
            {
                mods.Add(new StatModifierData(StatType.AttackBonus, StatModifierType.Flat, 5f));
                mods.Add(new StatModifierData(StatType.CriticalChanceBonus, StatModifierType.Flat, 0.05f));
            }
            else if (key.Contains("gold"))
            {
                mods.Add(new StatModifierData(StatType.Luck, StatModifierType.Flat, 0.05f));
            }
            else if (key.Contains("silver"))
            {
                mods.Add(new StatModifierData(StatType.MiningPowerBonus, StatModifierType.Flat, 1f));
            }
            else if (key.Contains("ruby"))
            {
                mods.Add(new StatModifierData(StatType.AttackBonus, StatModifierType.Flat, 4f));
                mods.Add(new StatModifierData(StatType.DamageMultiplier, StatModifierType.PercentAdd, 0.08f));
            }
            else if (key.Contains("emerald"))
            {
                mods.Add(new StatModifierData(StatType.AttackSpeed, StatModifierType.PercentAdd, 0.10f));
                mods.Add(new StatModifierData(StatType.MiningSpeed, StatModifierType.PercentAdd, 0.10f));
            }
            else if (key.Contains("sapphire"))
            {
                mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 8f));
                mods.Add(new StatModifierData(StatType.MaxStamina, StatModifierType.Flat, 30f));
            }
            else if (key.Contains("diamond"))
            {
                mods.Add(new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 25f));
                mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 6f));
                mods.Add(new StatModifierData(StatType.Luck, StatModifierType.Flat, 0.05f));
            }
            else
            {
                mods.Add(new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 10f));
            }
            return true;
        }

        if (key.Contains("boots"))
        {
            category = EquipmentCategory.Boots;
            mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 2f * materialTier));
            mods.Add(new StatModifierData(StatType.MoveSpeed, StatModifierType.PercentAdd, 0.04f + 0.02f * materialTier));
            if (materialTier >= 3)
            {
                mods.Add(new StatModifierData(StatType.KnockbackResistance, StatModifierType.Flat, 0.10f));
            }
            return true;
        }

        if (key.Contains("helmet"))
        {
            category = EquipmentCategory.Head;
            mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 3f * materialTier));
            mods.Add(new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 5f * materialTier));
            return true;
        }

        if (key.Contains("chestplate"))
        {
            category = EquipmentCategory.Body;
            mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 5f * materialTier));
            mods.Add(new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 10f * materialTier));
            return true;
        }

        if (key.Contains("amulet") || key.Contains("quiver") || key.Contains("backpack"))
        {
            category = EquipmentCategory.Accessory;
            if (key.Contains("speed"))
            {
                mods.Add(new StatModifierData(StatType.MoveSpeed, StatModifierType.PercentAdd, 0.12f));
                mods.Add(new StatModifierData(StatType.AttackSpeed, StatModifierType.PercentAdd, 0.08f));
            }
            else if (key.Contains("protection"))
            {
                mods.Add(new StatModifierData(StatType.Defense, StatModifierType.Flat, 12f));
                mods.Add(new StatModifierData(StatType.KnockbackResistance, StatModifierType.Flat, 0.15f));
            }
            else if (key.Contains("diamond"))
            {
                mods.Add(new StatModifierData(StatType.MiningSpeed, StatModifierType.PercentAdd, 0.15f));
                mods.Add(new StatModifierData(StatType.Luck, StatModifierType.Flat, 0.05f));
            }
            else if (key.Contains("backpack"))
            {
                mods.Add(new StatModifierData(StatType.PickupRadius, StatModifierType.Flat, 1.5f));
                mods.Add(new StatModifierData(StatType.MaxStamina, StatModifierType.Flat, 40f));
            }
            else
            {
                mods.Add(new StatModifierData(StatType.Luck, StatModifierType.Flat, 0.03f * Mathf.Max(1, materialTier - 1)));
                mods.Add(new StatModifierData(StatType.MiningPowerBonus, StatModifierType.Flat, 1f));
            }
            return true;
        }

        return false;
    }

    private static int ResolveMaterialTier(string key)
    {
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson")) return 5;
        if (key.Contains("platinum") || key.Contains("fairy") || key.Contains("frost") || key.Contains("diamond")) return 4;
        if (key.Contains("gold") || key.Contains("iron") || key.Contains("ruby") || key.Contains("emerald") || key.Contains("sapphire")) return 3;
        if (key.Contains("copper") || key.Contains("silver")) return 2;
        return 1;
    }

    private static T EnsureComponent<T>(GameObject go) where T : Component
    {
        T comp = go.GetComponent<T>();
        if (comp == null) comp = go.AddComponent<T>();
        return comp;
    }

    private static void AssignSerializedReference(Object target, string fieldName, Object reference)
    {
        if (target == null) return;
        SerializedObject so = new SerializedObject(target);
        SerializedProperty prop = so.FindProperty(fieldName);
        if (prop != null)
        {
            prop.objectReferenceValue = reference;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }
    }

    private static void EnsureFolder(string assetPath)
    {
        string[] parts = assetPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
