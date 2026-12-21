using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// BF-19: one menu, Tools > Map > Build Animal Menu (open the Main scene first).
// 1. Creates / updates one live-animal item per species (Assets/Data/InventoryItem/Animal/Ranch/live_*.asset),
//    assigns it to AnimalSpecies.liveItem and refreshes the scene's ItemDatabase.
// 2. Builds the right-click menu panel (title + status line + Feed / Take out buttons; BF-20 removed Pet) on its own Screen Space Overlay canvas
//    and wires it into AnimalActionMenu. Safe to rerun: the old "AnimalActionMenu" object is replaced.
// The panel is a starting point; restyle it in the scene afterwards. Runtime code never creates UI.
public static class AnimalMenuBuilder
{
    private const string SpeciesFolder = "Assets/Data/Ranch";
    private const string ItemFolder = "Assets/Data/InventoryItem/Animal/Ranch";
    private const string RootName = "AnimalActionMenu";

    // Sell price below the purchase price of the young animal; tamed wild animals sell high.
    private static readonly (string file, string id, string name, int price)[] LiveItems =
    {
        ("Chicken", "live_chicken", "Gà Lớn (Adult Chicken)", 500),
        ("Duck", "live_duck", "Vịt Lớn (Adult Duck)", 700),
        ("Cow", "live_cow", "Bò Lớn (Adult Cow)", 900),
        ("Goat", "live_goat", "Dê Lớn (Adult Goat)", 1200),
        ("Sheep", "live_sheep", "Cừu Lớn (Adult Sheep)", 1500),
        ("Rabbit", "live_rabbit", "Thỏ Thuần Hoá (Tamed Rabbit)", 1200),
        ("Deer", "live_deer", "Hươu Thuần Hoá (Tamed Deer)", 5000)
    };

    private static readonly Color PanelColor = new Color(0.16f, 0.11f, 0.07f, 0.94f);
    private static readonly Color ButtonColor = new Color(0.93f, 0.80f, 0.56f, 1f);
    private static readonly Color TitleColor = new Color(1f, 0.95f, 0.82f, 1f);
    private static readonly Color LabelColor = new Color(0.25f, 0.15f, 0.07f, 1f);

    [MenuItem("Tools/Map/Build Animal Menu")]
    public static void Build()
    {
        if (Object.FindObjectsByType<RanchManager>(FindObjectsInactive.Include).Length == 0)
        {
            EditorUtility.DisplayDialog("Build Animal Menu", "Hãy mở scene Main (có RanchManager) trước khi chạy.", "OK");
            return;
        }

        int items = BuildLiveItems();
        RefreshItemDatabase();
        BuildMenu();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        string message = $"Đã tạo / cập nhật {items} vật phẩm con vật lớn và dựng menu chuột phải (Cho ăn / Lấy ra khỏi chuồng)."
                         + "\nCó thể chỉnh lại hình menu trong object AnimalActionMenu > Panel."
                         + "\n\nNhớ Ctrl+S để lưu scene.";
        Debug.Log($"[AnimalMenuBuilder] Built {items} live animal items and the animal action menu.");
        EditorUtility.DisplayDialog("Build Animal Menu", message, "OK");
    }

    // ---------------------------------------------------------------- items

    private static int BuildLiveItems()
    {
        int count = 0;
        foreach ((string file, string id, string name, int price) in LiveItems)
        {
            AnimalSpecies species = AssetDatabase.LoadAssetAtPath<AnimalSpecies>($"{SpeciesFolder}/{file}.asset");
            if (species == null)
            {
                Debug.LogWarning($"[AnimalMenuBuilder] Species asset '{file}' not found, skipped.");
                continue;
            }

            string path = $"{ItemFolder}/{id}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, path);
            }

            string house = species.home == AnimalHome.Coop ? "chuồng gà" : "chuồng bò";
            string wild = species.purchaseItem == null ? " Thú hoang đã thuần hoá nên bán được giá cao." : "";
            Sprite[] frames = species.FramesFor(0, true);

            SerializedObject so = new SerializedObject(item);
            so.FindProperty("itemID").stringValue = id;
            so.FindProperty("itemName").stringValue = name;
            so.FindProperty("description").stringValue =
                $"{species.displayName} đã lớn, lấy ra từ chuồng. Bỏ vào thùng giao hàng để bán, hoặc cầm trên tay chuột phải vào bãi {house} để thả lại.{wild}";
            so.FindProperty("icon").objectReferenceValue = frames != null && frames.Length > 0 ? frames[0] : null;
            so.FindProperty("itemType").enumValueIndex = (int)ItemType.AnimalProduct;
            so.FindProperty("maxStack").intValue = 10;
            so.FindProperty("buyPrice").intValue = 0;
            so.FindProperty("sellPrice").intValue = price;
            so.FindProperty("canSell").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(item);

            species.liveItem = item;
            EditorUtility.SetDirty(species);
            count++;
        }
        AssetDatabase.SaveAssets();
        return count;
    }

    private static void RefreshItemDatabase()
    {
        foreach (ItemDatabase database in Object.FindObjectsByType<ItemDatabase>(FindObjectsInactive.Include))
        {
            database.GetItemData();
            EditorUtility.SetDirty(database);
        }
    }

    // ---------------------------------------------------------------- menu

    private static void BuildMenu()
    {
        GameObject existing = GameObject.Find(RootName);
        if (existing != null) Undo.DestroyObjectImmediate(existing);
        if (Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include).Length == 0)
            Debug.LogWarning("[AnimalMenuBuilder] The scene has no EventSystem; the menu buttons will not receive clicks.");

        TMP_FontAsset font = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include)
            .Select(t => t.font).FirstOrDefault(f => f != null) ?? TMP_Settings.defaultFontAsset;
        Sprite buttonSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        Sprite panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");

        GameObject root = new GameObject(RootName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(root, "Build Animal Menu");
        Canvas canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        CanvasScaler scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();
        AnimalActionMenu menu = root.AddComponent<AnimalActionMenu>();

        RectTransform panel = NewUI("Panel", root.transform);
        panel.anchorMin = panel.anchorMax = Vector2.zero;
        panel.pivot = new Vector2(0.5f, 0f);
        panel.sizeDelta = new Vector2(320f, 0f);
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.sprite = panelSprite;
        panelImage.type = Image.Type.Sliced;
        panelImage.color = PanelColor;
        VerticalLayoutGroup layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(12, 12, 10, 12);
        layout.spacing = 6f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        ContentSizeFitter fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        TextMeshProUGUI title = NewText("Title", panel, font, 24f, TitleColor, "Con vật");
        title.fontStyle = FontStyles.Bold;
        title.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
        TextMeshProUGUI status = NewText("Status", panel, font, 18f, TitleColor, "Đã lớn");
        status.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

        (Button feed, TextMeshProUGUI feedLabel) = NewButton("FeedButton", panel, font, buttonSprite, "Cho ăn");
        (Button takeOut, TextMeshProUGUI takeOutLabel) = NewButton("TakeOutButton", panel, font, buttonSprite, "Lấy ra khỏi chuồng");

        SerializedObject so = new SerializedObject(menu);
        so.FindProperty("panel").objectReferenceValue = panel;
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("statusText").objectReferenceValue = status;
        so.FindProperty("feedButton").objectReferenceValue = feed;
        so.FindProperty("feedLabel").objectReferenceValue = feedLabel;
        so.FindProperty("takeOutButton").objectReferenceValue = takeOut;
        so.FindProperty("takeOutLabel").objectReferenceValue = takeOutLabel;
        so.ApplyModifiedPropertiesWithoutUndo();

        panel.gameObject.SetActive(false);   // AnimalActionMenu shows it on a right-click
    }

    private static RectTransform NewUI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, float size, Color color, string text)
    {
        TextMeshProUGUI label = NewUI(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    private static (Button, TextMeshProUGUI) NewButton(string name, Transform parent, TMP_FontAsset font, Sprite sprite, string text)
    {
        RectTransform rect = NewUI(name, parent);
        Image image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = ButtonColor;
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;

        TextMeshProUGUI label = NewText("Label", rect, font, 22f, LabelColor, text);
        RectTransform labelRect = label.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        return (button, label);
    }
}
