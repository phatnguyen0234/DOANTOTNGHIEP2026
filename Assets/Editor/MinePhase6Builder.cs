using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Công cụ Editor dựng trọn bộ tài nguyên UI Phase 6:
// - 3 BlitzyUI.Screen Prefabs trong Assets/Resources/Prefabs/UI/Screens/
//   (MineEntranceScreen, MineElevatorScreen, MineKnockoutScreen)
// - Gán MineFloorDatabase vào MineEntrance.prefab
// - Thêm MineHUDCanvas (MineHUD + MineToastUI) và MineAudioFeedback vào Mine.unity
public static class MinePhase6Builder
{
    private const string ScreensResourceFolder = "Assets/Resources/Prefabs/UI/Screens";
    private const string EntranceScreenPath = ScreensResourceFolder + "/MineEntranceScreen.prefab";
    private const string ElevatorScreenPath = ScreensResourceFolder + "/MineElevatorScreen.prefab";
    private const string KnockoutScreenPath = ScreensResourceFolder + "/MineKnockoutScreen.prefab";

    private const string MineEntrancePrefabPath = "Assets/Prefabs/Mining/MineEntrance.prefab";
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";
    private const string MainScenePath = "Assets/Scenes/Main.unity";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";
    private const string SharedUiPrefabFolder = "Assets/Prefabs/UI";
    private const string SharedHotBarPrefabPath = SharedUiPrefabFolder + "/HotBar.prefab";
    private const string DeprecatedMineHotbarPrefabPath = "Assets/Prefabs/Mining/UI/MineHotbar.prefab";
    private const int UILayer = 5;

    // MineHUD chỉ còn thanh HP: object con duy nhất được giữ lại và kích thước panel tương ứng
    private const string HudHealthBarName = "HealthBar";
    private static readonly Vector2 HudPanelSize = new Vector2(300f, 22f);

    private static readonly Color BackdropColor = new Color(0f, 0f, 0f, 0.58f);
    private static readonly Color PanelColor = new Color(0.14f, 0.13f, 0.18f, 0.96f);
    private static readonly Color PrimaryBtnColor = new Color(0.22f, 0.50f, 0.30f, 1f);
    private static readonly Color SecondaryBtnColor = new Color(0.22f, 0.36f, 0.55f, 1f);
    private static readonly Color NeutralBtnColor = new Color(0.35f, 0.33f, 0.38f, 1f);
    private static readonly Color DangerBtnColor = new Color(0.62f, 0.22f, 0.20f, 1f);

    [MenuItem("Tools/Mining/Build Phase 6 UI Assets")]
    public static void BuildPhase6Assets()
    {
        EnsureFolder(ScreensResourceFolder);

        BuildEntranceScreenPrefab();
        BuildElevatorScreenPrefab();
        BuildKnockoutScreenPrefab();
        LinkDatabaseToEntrancePrefab();
        UpgradeMineSceneWithHUDAndAudio();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("<color=green>[MinePhase6Builder]</color> Đã dựng xong toàn bộ UI Phase 6 (3 BlitzyUI Screens + MineHUD + MineToastUI + MineAudioFeedback + UIManager + HotBar dùng chung)!");
    }

    // Chỉ dựng lại prefab MineElevatorScreen (lưới mốc tầng có cuộn cho 120 tầng) mà không chạm vào scene.
    [MenuItem("Tools/Mining/Rebuild Mine Elevator Screen")]
    public static void RebuildElevatorScreenMenu()
    {
        EnsureFolder(ScreensResourceFolder);
        BuildElevatorScreenPrefab();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"<color=green>[MinePhase6Builder]</color> Đã dựng lại '{ElevatorScreenPath}'.");
    }

    // Dọn MineHUD trong Mine.unity chỉ còn thanh HP mà không dựng lại toàn bộ Phase 6.
    [MenuItem("Tools/Mining/Clean Up Mine HUD (Health Bar Only)")]
    public static void CleanUpMineHudMenu()
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase6Builder] Không tìm thấy '{MineScenePath}'.");
            return;
        }

        Scene previousActive = SceneManager.GetActiveScene();
        bool alreadyOpen = previousActive.path == MineScenePath;
        Scene mineScene = alreadyOpen
            ? previousActive
            : EditorSceneManager.OpenScene(MineScenePath, OpenSceneMode.Additive);

        try
        {
            MineHUD hud = FindComponentInScene<MineHUD>(mineScene);
            if (hud == null)
            {
                Debug.LogWarning("[MinePhase6Builder] Không tìm thấy MineHUD trong Mine.unity.");
                return;
            }

            int changes = StripHudToHealthBarOnly(hud);
            if (changes > 0)
            {
                EditorSceneManager.MarkSceneDirty(mineScene);
                EditorSceneManager.SaveScene(mineScene);
            }
            Debug.Log($"<color=green>[MinePhase6Builder]</color> Dọn MineHUD xong ({changes} thay đổi). HUD chỉ còn HealthBar.");
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(mineScene, removeScene: true);
            }
        }
    }

    // Giữ lại HealthBar, xóa mọi object con khác, nền Image và layout của MineHUD; idempotent (chạy lại không đổi gì thêm).
    private static int StripHudToHealthBarOnly(MineHUD hud)
    {
        if (hud == null) return 0;

        int changes = 0;
        GameObject root = hud.gameObject;

        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = root.transform.GetChild(i);
            if (child.name == HudHealthBarName) continue;
            Object.DestroyImmediate(child.gameObject);
            changes++;
        }

        // Gỡ layout để HealthBar tự phủ kín MineHUD, gỡ Image nền tối của panel cũ
        changes += DestroyComponentIfExists<ContentSizeFitter>(root);
        changes += DestroyComponentIfExists<VerticalLayoutGroup>(root);
        changes += DestroyComponentIfExists<Image>(root);

        RectTransform hudRect = root.GetComponent<RectTransform>();
        if (hudRect != null && hudRect.sizeDelta != HudPanelSize)
        {
            hudRect.sizeDelta = HudPanelSize;
            changes++;
        }

        Transform healthBar = root.transform.Find(HudHealthBarName);
        if (healthBar != null)
        {
            changes += DestroyComponentIfExists<LayoutElement>(healthBar.gameObject);

            RectTransform hpRect = healthBar.GetComponent<RectTransform>();
            if (hpRect != null && (hpRect.anchorMin != Vector2.zero || hpRect.anchorMax != Vector2.one ||
                                   hpRect.offsetMin != Vector2.zero || hpRect.offsetMax != Vector2.zero))
            {
                StretchFull(hpRect);
                changes++;
            }
        }
        else
        {
            Debug.LogWarning("[MinePhase6Builder] MineHUD không có object 'HealthBar'. Hãy xóa MineHUDCanvas rồi chạy lại Phase 6 để dựng mới.");
        }

        if (changes > 0)
        {
            EditorUtility.SetDirty(root);
        }

        return changes;
    }

    private static int DestroyComponentIfExists<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        if (component == null) return 0;
        Object.DestroyImmediate(component);
        return 1;
    }

    [MenuItem("Tools/Mining/Setup Shared HotBar Prefab (Main -> Mine)")]
    public static void SetupSharedHotBarFromMainMenu()
    {
        SetupMineUIManagerAndHotbarMenu();
    }

    [MenuItem("Tools/Mining/Setup Mine UIManager & Hotbar")]
    public static void SetupMineUIManagerAndHotbarMenu()
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase6Builder] Không tìm thấy '{MineScenePath}'. Hãy chạy Phase 1 Builder trước.");
            return;
        }

        EnsureSharedHotBarPrefabFromMain();

        Scene previousActive = SceneManager.GetActiveScene();
        Scene loadedMine = SceneManager.GetSceneByPath(MineScenePath);
        bool alreadyOpen = loadedMine.IsValid() && loadedMine.isLoaded;
        Scene mineScene = alreadyOpen
            ? loadedMine
            : EditorSceneManager.OpenScene(MineScenePath, OpenSceneMode.Additive);

        SceneManager.SetActiveScene(mineScene);

        try
        {
            SetupMineUIManagerAndHotbarInScene(mineScene);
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

        if (AssetDatabase.LoadAssetAtPath<GameObject>(DeprecatedMineHotbarPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(DeprecatedMineHotbarPrefabPath);
            Debug.Log($"[MinePhase6Builder] Đã dọn prefab cũ '{DeprecatedMineHotbarPrefabPath}' để dùng chung '{SharedHotBarPrefabPath}'.");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("<color=green>[MinePhase6Builder]</color> Đã đồng bộ HotBar.prefab từ Main.unity sang Mine.unity (kèm UIManager + MineUIRootCanvas, túi đồ dùng InventoryScreen.prefab).");
    }

    public static GameObject EnsureSharedHotBarPrefabFromMain()
    {
        EnsureFolder(SharedUiPrefabFolder);

        GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(SharedHotBarPrefabPath);
        if (existing != null &&
            existing.GetComponentInChildren<HotbarUI>(true) != null &&
            existing.GetComponentInChildren<HotbarController>(true) != null)
        {
            return existing;
        }

        if (!File.Exists(MainScenePath))
        {
            Debug.LogWarning($"[MinePhase6Builder] Không tìm thấy '{MainScenePath}' để trích xuất HotBar thành Prefab.");
            return null;
        }

        Scene previousActive = SceneManager.GetActiveScene();
        Scene loadedMain = SceneManager.GetSceneByPath(MainScenePath);
        bool alreadyOpen = loadedMain.IsValid() && loadedMain.isLoaded;
        Scene mainScene = alreadyOpen
            ? loadedMain
            : EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Additive);

        try
        {
            HotbarUI hotbarUi = FindComponentInScene<HotbarUI>(mainScene);
            if (hotbarUi == null)
            {
                Debug.LogWarning("[MinePhase6Builder] Không tìm thấy HotbarUI trên Main.unity.");
                return null;
            }

            GameObject hotbarGo = hotbarUi.gameObject;

            // Đảm bảo có CanvasGroup để ẩn/hiện mượt theo sự kiện UIManager.OnAnyScreenActiveChanged
            CanvasGroup cg = hotbarGo.GetComponent<CanvasGroup>();
            if (cg == null)
            {
                cg = hotbarGo.AddComponent<CanvasGroup>();
            }

            SerializedObject hotbarSo = new SerializedObject(hotbarUi);
            SerializedProperty cgProp = hotbarSo.FindProperty("hotbarCanvasGroup");
            if (cgProp != null && cgProp.objectReferenceValue == null)
            {
                cgProp.objectReferenceValue = cg;
                hotbarSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Chuyển HotBar trên Main.unity thành Prefab tại chỗ bằng SaveAsPrefabAssetAndConnect
            // -> giữ nguyên 100% các tham chiếu trên Main.unity (FarmInputController, BagInventory, ToolTest...)
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAssetAndConnect(
                hotbarGo,
                SharedHotBarPrefabPath,
                InteractionMode.AutomatedAction);

            EditorSceneManager.MarkSceneDirty(mainScene);
            EditorSceneManager.SaveScene(mainScene);
            Debug.Log($"[MinePhase6Builder] Đã chuyển '{hotbarGo.name}' trên Main.unity thành Prefab dùng chung tại '{SharedHotBarPrefabPath}'.");
            return savedPrefab;
        }
        finally
        {
            if (!alreadyOpen)
            {
                EditorSceneManager.CloseScene(mainScene, removeScene: true);
            }

            if (previousActive.IsValid() && previousActive.isLoaded)
            {
                SceneManager.SetActiveScene(previousActive);
            }
        }
    }

    public static void SetupMineUIManagerAndHotbarInScene(Scene mineScene)
    {
        // 1. Xóa InventoryCanvas cũ (chứa BagContainer đang bật sẵn) và các InventoryUI tĩnh trong Mine.unity
        GameObject[] roots = mineScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            if (root == null) continue;

            if (root.name == "InventoryCanvas" ||
                root.name == "UIManager_Blitzy" ||
                root.name == "UIManager_RootCanvas" ||
                root.GetComponentInChildren<InventoryUI>(includeInactive: true) != null)
            {
                Debug.Log($"[MinePhase6Builder] Đã gỡ UI Inventory cũ khỏi Mine.unity: '{root.name}'.");
                Object.DestroyImmediate(root);
            }
        }

        // 2. Tạo hoặc lấy MineUIRootCanvas (SortingOrder = 0, Scaler 1600x900 Match 0.5 khớp Main.unity)
        Canvas rootCanvas = FindCanvasByNameInScene(mineScene, "MineUIRootCanvas");
        if (rootCanvas == null)
        {
            GameObject canvasGo = new GameObject("MineUIRootCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.layer = UILayer;

            rootCanvas = canvasGo.GetComponent<Canvas>();
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            rootCanvas.sortingOrder = 0;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
        }
        else
        {
            rootCanvas.gameObject.layer = UILayer;
            rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            rootCanvas.sortingOrder = 0;
        }

        // 3. Gắn HotBar.prefab dùng chung từ Main.unity vào MineUIRootCanvas (thay thế MineHotbar cũ nếu có)
        GameObject sharedHotBarPrefab = EnsureSharedHotBarPrefabFromMain();
        HotbarController hotbarController = null;

        HotbarUI[] existingHotbars = rootCanvas.GetComponentsInChildren<HotbarUI>(includeInactive: true);
        for (int i = 0; i < existingHotbars.Length; i++)
        {
            HotbarUI hb = existingHotbars[i];
            if (hb == null) continue;

            string sourcePath = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(hb.gameObject);
            if (sourcePath == SharedHotBarPrefabPath && hotbarController == null)
            {
                hotbarController = hb.GetComponentInChildren<HotbarController>(includeInactive: true);
                hb.transform.SetAsFirstSibling();
            }
            else
            {
                Debug.Log($"[MinePhase6Builder] Thay thế Hotbar cũ '{hb.gameObject.name}' bằng '{SharedHotBarPrefabPath}'.");
                Object.DestroyImmediate(hb.gameObject);
            }
        }

        if (hotbarController == null && sharedHotBarPrefab != null)
        {
            GameObject hotbarInstance = PrefabUtility.InstantiatePrefab(sharedHotBarPrefab, rootCanvas.transform) as GameObject;
            if (hotbarInstance != null)
            {
                hotbarInstance.transform.SetAsFirstSibling();
                hotbarController = hotbarInstance.GetComponentInChildren<HotbarController>(includeInactive: true);
            }
        }

        // 4. Đặt sẵn UIManager trong Mine.unity giống Main.unity (không để tự sinh UIManager_Blitzy runtime)
        BlitzyUI.UIManager uiManager = FindComponentInScene<BlitzyUI.UIManager>(mineScene);
        if (uiManager == null)
        {
            GameObject uiManagerGo = new GameObject("UIManager");
            uiManager = uiManagerGo.AddComponent<BlitzyUI.UIManager>();
        }

        uiManager.resourcePrefabDirectory = "Prefabs/UI/Screens";
        uiManager.rootCanvas = rootCanvas;
        uiManager.inputOrderFixEnabled = true;
        uiManager.handleEscapeKey = true;
        EditorUtility.SetDirty(uiManager);

        // 5. Hạ MineHUDCanvas về SortingOrder = 0 để không vẽ đè lên InventoryScreen (Order = 1)
        Canvas hudCanvas = FindCanvasByNameInScene(mineScene, "MineHUDCanvas");
        if (hudCanvas != null)
        {
            hudCanvas.sortingOrder = 0;
            EditorUtility.SetDirty(hudCanvas);
        }

        // 6. Nối HotbarController mới vào MineActionController
        MineActionController actionCtrl = FindComponentInScene<MineActionController>(mineScene);
        if (actionCtrl != null && hotbarController != null)
        {
            SerializedObject actionSo = new SerializedObject(actionCtrl);
            actionSo.FindProperty("hotbarController").objectReferenceValue = hotbarController;
            actionSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(actionCtrl);
        }
    }

    private static Canvas FindCanvasByNameInScene(Scene scene, string canvasName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name == canvasName)
            {
                Canvas c = roots[i].GetComponent<Canvas>();
                if (c != null) return c;
            }
        }
        return null;
    }

    private static void BuildEntranceScreenPrefab()
    {
        GameObject root = CreateScreenRoot("MineEntranceScreen");
        try
        {
            MineEntranceScreen screen = root.AddComponent<MineEntranceScreen>();
            CreateBackdrop(root.transform, BackdropColor);

            RectTransform panel = CreateCenteredPanel(root.transform, "Panel", new Vector2(540f, 400f), PanelColor);
            VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(36, 36, 32, 32);
            layout.spacing = 18f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TMP_Text title = CreateLabel(panel, "TitleText", "HẦM MỎ – THE MINES", 32f, new Color(1f, 0.88f, 0.52f), 46f);
            TMP_Text progress = CreateLabel(panel, "ProgressText", "Tầng sâu nhất đã đạt: 0", 22f, Color.white, 34f);

            Button enterBtn = CreateButton(panel, "EnterFloor1Button", "Vào Tầng 1", PrimaryBtnColor, 58f);
            Button elevatorBtn = CreateButton(panel, "OpenElevatorButton", "Thang Máy", SecondaryBtnColor, 58f);
            Button closeBtn = CreateButton(panel, "CloseButton", "Đóng (ESC)", NeutralBtnColor, 48f);

            screen.ConfigureReferences(title, progress, enterBtn, elevatorBtn, closeBtn);

            PrefabUtility.SaveAsPrefabAsset(root, EntranceScreenPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void BuildElevatorScreenPrefab()
    {
        GameObject root = CreateScreenRoot("MineElevatorScreen");
        try
        {
            MineElevatorScreen screen = root.AddComponent<MineElevatorScreen>();
            CreateBackdrop(root.transform, BackdropColor);

            RectTransform panel = CreateCenteredPanel(root.transform, "Panel", new Vector2(780f, 600f), PanelColor);
            VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(36, 36, 32, 32);
            layout.spacing = 16f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TMP_Text title = CreateLabel(panel, "TitleText", "THANG MÁY HẦM MỎ", 30f, new Color(0.58f, 0.86f, 1f), 44f);
            TMP_Text subtitle = CreateLabel(panel, "SubtitleText", "Mốc cao nhất đã mở: Tầng 1", 20f, new Color(0.88f, 0.88f, 0.92f), 30f);

            // Lưới mốc tầng có thanh cuộn: 120 tầng / mốc mỗi 5 tầng = 25 nút, 5 cột
            GameObject scrollGo = new GameObject("FloorScrollView", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(panel, false);
            scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.18f);
            LayoutElement scrollLe = scrollGo.GetComponent<LayoutElement>();
            scrollLe.preferredHeight = 340f;
            scrollLe.flexibleHeight = 1f;

            GameObject viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
            viewportGo.transform.SetParent(scrollGo.transform, false);
            RectTransform viewportRt = viewportGo.GetComponent<RectTransform>();
            StretchFull(viewportRt);

            GameObject listGo = new GameObject("FloorListContainer", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            listGo.transform.SetParent(viewportGo.transform, false);
            RectTransform listRt = listGo.GetComponent<RectTransform>();
            listRt.anchorMin = new Vector2(0f, 1f);
            listRt.anchorMax = new Vector2(1f, 1f);
            listRt.pivot = new Vector2(0.5f, 1f);
            listRt.anchoredPosition = Vector2.zero;
            listRt.sizeDelta = Vector2.zero;

            GridLayoutGroup grid = listGo.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(10, 10, 10, 10);
            grid.cellSize = new Vector2(128f, 60f);
            grid.spacing = new Vector2(10f, 10f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.childAlignment = TextAnchor.UpperCenter;

            ContentSizeFitter fitter = listGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.viewport = viewportRt;
            scroll.content = listRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            Button templateBtn = CreateButton(listGo.transform, "FloorButtonTemplate", "Tầng 1", PrimaryBtnColor, 60f);
            TMP_Text templateLabel = templateBtn.GetComponentInChildren<TMP_Text>();
            if (templateLabel != null) templateLabel.fontSize = 20f;
            templateBtn.gameObject.SetActive(false);

            Button backBtn = CreateButton(panel, "BackButton", "Quay lại (ESC)", NeutralBtnColor, 48f);

            screen.ConfigureReferences(title, subtitle, listGo.transform, templateBtn, backBtn);

            PrefabUtility.SaveAsPrefabAsset(root, ElevatorScreenPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void BuildKnockoutScreenPrefab()
    {
        GameObject root = CreateScreenRoot("MineKnockoutScreen");
        try
        {
            MineKnockoutScreen screen = root.AddComponent<MineKnockoutScreen>();
            CreateBackdrop(root.transform, new Color(0.18f, 0.02f, 0.02f, 0.72f));

            RectTransform panel = CreateCenteredPanel(root.transform, "Panel", new Vector2(580f, 340f), PanelColor);
            VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(36, 36, 32, 32);
            layout.spacing = 22f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            TMP_Text title = CreateLabel(panel, "TitleText", "BẠN ĐÃ GỤC NGÃ", 34f, new Color(1f, 0.45f, 0.42f), 46f);
            TMP_Text msg = CreateLabel(panel, "MessageText", "Bạn đã gục ngã trong hầm mỏ và sẽ được đưa về nông trại.", 22f, Color.white, 96f);
            Button returnBtn = CreateButton(panel, "ReturnToFarmButton", "Trở về Nông trại", DangerBtnColor, 56f);

            screen.ConfigureReferences(title, msg, returnBtn);

            PrefabUtility.SaveAsPrefabAsset(root, KnockoutScreenPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static void LinkDatabaseToEntrancePrefab()
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        GameObject entrancePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MineEntrancePrefabPath);
        if (db == null || entrancePrefab == null) return;

        using (PrefabUtility.EditPrefabContentsScope scope = new PrefabUtility.EditPrefabContentsScope(MineEntrancePrefabPath))
        {
            MineEntrance entrance = scope.prefabContentsRoot.GetComponent<MineEntrance>();
            if (entrance != null)
            {
                entrance.SetFloorDatabase(db);
            }
        }
    }

    private static void UpgradeMineSceneWithHUDAndAudio()
    {
        if (!File.Exists(MineScenePath))
        {
            Debug.LogWarning($"[MinePhase6Builder] Không tìm thấy '{MineScenePath}'. Hãy chạy Phase 1 Builder trước.");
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
            // 1. Gắn MineAudioFeedback lên MineSystem
            MineSystem mineSystem = FindComponentInScene<MineSystem>(mineScene);
            if (mineSystem != null && mineSystem.GetComponent<MineAudioFeedback>() == null)
            {
                mineSystem.gameObject.AddComponent<MineAudioFeedback>();
            }

            // 2. Tạo MineHUDCanvas (MineHUD + MineToastUI) nếu chưa có
            MineHUD existingHud = FindComponentInScene<MineHUD>(mineScene);
            if (existingHud == null)
            {
                BuildMineHUDCanvas();
            }
            else
            {
                StripHudToHealthBarOnly(existingHud);
            }

            // 3. Cấu hình UIManager + MineUIRootCanvas + MineHotbar sạch (thay thế InventoryCanvas cũ)
            SetupMineUIManagerAndHotbarInScene(mineScene);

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

    private static void BuildMineHUDCanvas()
    {
        GameObject canvasGo = new GameObject("MineHUDCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;

        CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.matchWidthOrHeight = 0.5f;

        // --- HUD góc trên-trái: chỉ chứa thanh HP ---
        GameObject hudRoot = new GameObject("MineHUD", typeof(RectTransform), typeof(CanvasGroup));
        hudRoot.transform.SetParent(canvasGo.transform, false);

        RectTransform hudRect = hudRoot.GetComponent<RectTransform>();
        hudRect.anchorMin = new Vector2(0f, 1f);
        hudRect.anchorMax = new Vector2(0f, 1f);
        hudRect.pivot = new Vector2(0f, 1f);
        hudRect.anchoredPosition = new Vector2(20f, -20f);
        hudRect.sizeDelta = HudPanelSize;

        CanvasGroup hudCg = hudRoot.GetComponent<CanvasGroup>();
        hudCg.blocksRaycasts = false;

        // Thanh HP phủ kín MineHUD (ẩn mặc định cho tới khi MineHUD bind được PlayerHealth)
        GameObject hpRoot = new GameObject(HudHealthBarName, typeof(RectTransform), typeof(Image));
        hpRoot.transform.SetParent(hudRoot.transform, false);
        StretchFull(hpRoot.GetComponent<RectTransform>());
        Image hpBg = hpRoot.GetComponent<Image>();
        hpBg.color = new Color(0.22f, 0.08f, 0.08f, 0.9f);
        hpBg.raycastTarget = false;

        GameObject hpFillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        hpFillGo.transform.SetParent(hpRoot.transform, false);
        StretchFull(hpFillGo.GetComponent<RectTransform>());
        Image hpFill = hpFillGo.GetComponent<Image>();
        hpFill.color = new Color(0.85f, 0.22f, 0.22f, 1f);
        hpFill.type = Image.Type.Filled;
        hpFill.fillMethod = Image.FillMethod.Horizontal;
        hpFill.fillAmount = 1f;
        hpFill.raycastTarget = false;

        GameObject hpTxtGo = new GameObject("HpText", typeof(RectTransform), typeof(TextMeshProUGUI));
        hpTxtGo.transform.SetParent(hpRoot.transform, false);
        StretchFull(hpTxtGo.GetComponent<RectTransform>());
        TextMeshProUGUI hpTxt = hpTxtGo.GetComponent<TextMeshProUGUI>();
        hpTxt.text = "HP 100/100";
        hpTxt.fontSize = 15f;
        hpTxt.alignment = TextAlignmentOptions.Center;
        hpTxt.color = Color.white;
        hpTxt.raycastTarget = false;
        hpRoot.SetActive(false);

        MineHUD mineHud = hudRoot.AddComponent<MineHUD>();
        mineHud.ConfigureReferences(hudCg, hpRoot, hpFill, hpTxt);

        // --- Banner Toast góc trên-giữa ---
        GameObject toastRoot = new GameObject("MineToastUI", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
        toastRoot.transform.SetParent(canvasGo.transform, false);

        RectTransform toastRect = toastRoot.GetComponent<RectTransform>();
        toastRect.anchorMin = new Vector2(0.5f, 1f);
        toastRect.anchorMax = new Vector2(0.5f, 1f);
        toastRect.pivot = new Vector2(0.5f, 1f);
        toastRect.anchoredPosition = new Vector2(0f, -28f);
        toastRect.sizeDelta = new Vector2(540f, 58f);

        Image toastBg = toastRoot.GetComponent<Image>();
        toastBg.color = new Color(0.10f, 0.12f, 0.18f, 0.90f);
        toastBg.raycastTarget = false;

        CanvasGroup toastCg = toastRoot.GetComponent<CanvasGroup>();
        toastCg.alpha = 0f;
        toastCg.blocksRaycasts = false;
        toastCg.interactable = false;

        GameObject toastTxtGo = new GameObject("MessageText", typeof(RectTransform), typeof(TextMeshProUGUI));
        toastTxtGo.transform.SetParent(toastRoot.transform, false);
        StretchFull(toastTxtGo.GetComponent<RectTransform>());
        TextMeshProUGUI toastTmp = toastTxtGo.GetComponent<TextMeshProUGUI>();
        toastTmp.text = string.Empty;
        toastTmp.fontSize = 24f;
        toastTmp.alignment = TextAlignmentOptions.Center;
        toastTmp.color = Color.white;
        toastTmp.raycastTarget = false;

        MineToastUI toastUi = toastRoot.AddComponent<MineToastUI>();
        toastUi.ConfigureReferences(toastCg, toastBg, toastTmp);
    }

    private static GameObject CreateScreenRoot(string screenName)
    {
        GameObject root = new GameObject(screenName, typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        StretchFull(root.GetComponent<RectTransform>());
        return root;
    }

    private static void CreateBackdrop(Transform parent, Color color)
    {
        GameObject bg = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(parent, false);
        StretchFull(bg.GetComponent<RectTransform>());
        bg.GetComponent<Image>().color = color;
    }

    private static RectTransform CreateCenteredPanel(Transform parent, string name, Vector2 size, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        RectTransform rt = panel.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = Vector2.zero;
        panel.GetComponent<Image>().color = color;
        return rt;
    }

    private static TMP_Text CreateLabel(Transform parent, string name, string text, float fontSize, Color color, float height)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = height;

        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button CreateButton(Transform parent, string name, string label, Color color, float height)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().preferredHeight = height;

        Image img = go.GetComponent<Image>();
        img.color = color;

        Button btn = go.GetComponent<Button>();
        btn.targetGraphic = img;

        GameObject txtGo = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(go.transform, false);
        StretchFull(txtGo.GetComponent<RectTransform>());

        TextMeshProUGUI tmp = txtGo.GetComponent<TextMeshProUGUI>();
        tmp.text = label;
        tmp.fontSize = 23f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;

        return btn;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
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
