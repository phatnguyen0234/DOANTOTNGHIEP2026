using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

// Công cụ Editor dựng thanh HP đặt cạnh thanh Stamina:
// 1. Đồng bộ thiết lập import của Health_Fill.png theo Stamina_Fill.png (Sprite, Point, PPU 16, không nén)
// 2. Main.unity: nhân bản StaminaBar thành HealthBar (HealthUI + Health_Fill) đặt ngay bên trái
// 3. Mine.unity: chép cặp StaminaBar + HealthBar từ Main vào MineHUDCanvas (góc dưới-phải như ở Main)
// Idempotent: scene nào đã có HealthUI thì bỏ qua, chạy lại không nhân bản object.
public static class PlayerHudBarsBuilder
{
    private const string MainScenePath = "Assets/Scenes/Main.unity";
    private const string MineScenePath = "Assets/Scenes/Mine.unity";
    private const string StaminaFillPath = "Assets/Sprites/Stamina_Fill.png";
    private const string HealthFillPath = "Assets/Sprites/Health_Fill.png";
    private const string MineHudCanvasName = "MineHUDCanvas";

    private const string HealthBarName = "HealthBar";
    private const string HealthFillName = "HealthFill";
    private const string HealthTextName = "HealthText";

    // Khoảng cách tâm-tâm giữa thanh HP và thanh Stamina (khung rộng 56.25 đơn vị UI)
    private const float BarSpacing = 70f;

    [MenuItem("Tools/Player HUD/Add Health Bar Next To Stamina (Main + Mine)")]
    public static void BuildHealthBars()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Sprite healthFill = EnsureHealthFillImport();
        if (healthFill == null)
        {
            Debug.LogError($"[PlayerHudBarsBuilder] Không tải được Sprite '{HealthFillPath}'.");
            return;
        }

        Scene mainScene = OpenSceneAdditive(MainScenePath, out bool mainWasOpen);
        Scene mineScene = default;
        bool mineWasOpen = true;

        try
        {
            if (!mainScene.IsValid())
            {
                Debug.LogError($"[PlayerHudBarsBuilder] Không mở được '{MainScenePath}'.");
                return;
            }

            GameObject mainHealthBar = EnsureMainHealthBar(mainScene, healthFill, out GameObject mainStaminaBar);
            if (mainHealthBar == null || mainStaminaBar == null) return;

            mineScene = OpenSceneAdditive(MineScenePath, out mineWasOpen);
            if (!mineScene.IsValid())
            {
                Debug.LogError($"[PlayerHudBarsBuilder] Không mở được '{MineScenePath}'.");
                return;
            }

            EnsureMineBars(mineScene, mainStaminaBar, mainHealthBar);

            Debug.Log("<color=green>[PlayerHudBarsBuilder]</color> Đã dựng thanh HP cạnh thanh Stamina trong Main.unity và Mine.unity.");
        }
        finally
        {
            if (!mineWasOpen && mineScene.IsValid()) EditorSceneManager.CloseScene(mineScene, removeScene: true);
            if (!mainWasOpen && mainScene.IsValid()) EditorSceneManager.CloseScene(mainScene, removeScene: true);
        }
    }

    // Sao chép thiết lập import của Stamina_Fill sang Health_Fill để hai thanh hiển thị đồng nhất (pixel-art).
    private static Sprite EnsureHealthFillImport()
    {
        TextureImporter staminaImporter = AssetImporter.GetAtPath(StaminaFillPath) as TextureImporter;
        TextureImporter healthImporter = AssetImporter.GetAtPath(HealthFillPath) as TextureImporter;
        if (healthImporter == null) return null;

        if (staminaImporter != null)
        {
            TextureImporterSettings settings = new TextureImporterSettings();
            staminaImporter.ReadTextureSettings(settings);
            healthImporter.SetTextureSettings(settings);
            healthImporter.textureCompression = staminaImporter.textureCompression;
        }
        else
        {
            healthImporter.textureType = TextureImporterType.Sprite;
            healthImporter.spriteImportMode = SpriteImportMode.Single;
            healthImporter.spritePixelsPerUnit = 16f;
            healthImporter.filterMode = FilterMode.Point;
            healthImporter.mipmapEnabled = false;
            healthImporter.alphaIsTransparency = true;
            healthImporter.textureCompression = TextureImporterCompression.Uncompressed;
        }

        healthImporter.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(HealthFillPath);
    }

    private static GameObject EnsureMainHealthBar(Scene mainScene, Sprite healthFill, out GameObject staminaBar)
    {
        staminaBar = null;

        StaminaUI staminaUi = FindInScene<StaminaUI>(mainScene);
        if (staminaUi == null)
        {
            Debug.LogError("[PlayerHudBarsBuilder] Không tìm thấy StaminaUI trong Main.unity.");
            return null;
        }
        staminaBar = staminaUi.gameObject;

        HealthUI existing = FindInScene<HealthUI>(mainScene);
        if (existing != null)
        {
            Debug.Log("[PlayerHudBarsBuilder] Main.unity đã có HealthUI, bỏ qua bước tạo.");
            return existing.gameObject;
        }

        GameObject healthBar = CreateHealthBarFromStamina(staminaUi, healthFill);
        EditorSceneManager.MarkSceneDirty(mainScene);
        EditorSceneManager.SaveScene(mainScene);
        return healthBar;
    }

    // Nhân bản StaminaBar ngay cạnh nó, thay StaminaUI bằng HealthUI và đổi Sprite fill sang màu đỏ.
    private static GameObject CreateHealthBarFromStamina(StaminaUI staminaUi, Sprite healthFill)
    {
        GameObject staminaBar = staminaUi.gameObject;
        Transform parent = staminaBar.transform.parent;

        GameObject healthBar = Object.Instantiate(staminaBar, parent);
        healthBar.name = HealthBarName;
        healthBar.transform.SetSiblingIndex(staminaBar.transform.GetSiblingIndex());

        RectTransform staminaRect = staminaBar.GetComponent<RectTransform>();
        RectTransform healthRect = healthBar.GetComponent<RectTransform>();
        healthRect.anchoredPosition = staminaRect.anchoredPosition - new Vector2(BarSpacing, 0f);

        // Lấy tham chiếu fill/text trên bản sao (Instantiate đã tự trỏ lại vào object con của bản sao)
        StaminaUI clonedStaminaUi = healthBar.GetComponent<StaminaUI>();
        SerializedObject so = new SerializedObject(clonedStaminaUi);
        Image fill = so.FindProperty("energyImage").objectReferenceValue as Image;
        TextMeshProUGUI label = so.FindProperty("text").objectReferenceValue as TextMeshProUGUI;
        Object.DestroyImmediate(clonedStaminaUi);

        if (fill != null)
        {
            fill.sprite = healthFill;
            fill.color = Color.white;
            fill.gameObject.name = HealthFillName;
        }

        if (label != null)
        {
            label.text = "100/100";
            label.gameObject.name = HealthTextName;
        }

        HealthUI healthUi = healthBar.AddComponent<HealthUI>();
        healthUi.ConfigureReferences(fill, label, CreateHealthGradient());
        EditorUtility.SetDirty(healthBar);

        return healthBar;
    }

    // Sprite fill đã màu đỏ; gradient chỉ làm tối dần khi HP thấp (nhân màu).
    private static Gradient CreateHealthGradient()
    {
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.65f, 0.65f, 0.65f), 0f),
                new GradientColorKey(Color.white, 0.5f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(1f, 1f)
            });
        return gradient;
    }

    // Chép cặp thanh Stamina + HP từ Main vào MineHUDCanvas của Mine (giữ nguyên neo góc dưới-phải).
    private static void EnsureMineBars(Scene mineScene, GameObject mainStaminaBar, GameObject mainHealthBar)
    {
        if (FindInScene<HealthUI>(mineScene) != null || FindInScene<StaminaUI>(mineScene) != null)
        {
            Debug.Log("[PlayerHudBarsBuilder] Mine.unity đã có thanh HP/Stamina, bỏ qua bước chép.");
            return;
        }

        Canvas hudCanvas = FindCanvasByName(mineScene, MineHudCanvasName);
        if (hudCanvas == null)
        {
            Debug.LogError($"[PlayerHudBarsBuilder] Không tìm thấy '{MineHudCanvasName}' trong Mine.unity. Hãy chạy Tools → Mining → Build Phase 6 UI Assets trước.");
            return;
        }

        CopyIntoScene(mainHealthBar, mineScene, hudCanvas.transform);
        CopyIntoScene(mainStaminaBar, mineScene, hudCanvas.transform);

        EditorSceneManager.MarkSceneDirty(mineScene);
        EditorSceneManager.SaveScene(mineScene);
    }

    private static void CopyIntoScene(GameObject source, Scene targetScene, Transform targetParent)
    {
        GameObject copy = Object.Instantiate(source);
        copy.name = source.name;
        SceneManager.MoveGameObjectToScene(copy, targetScene);
        copy.transform.SetParent(targetParent, false);
        copy.transform.SetAsLastSibling();
        EditorUtility.SetDirty(copy);
    }

    private static Scene OpenSceneAdditive(string path, out bool wasOpen)
    {
        Scene scene = SceneManager.GetSceneByPath(path);
        wasOpen = scene.IsValid() && scene.isLoaded;
        if (wasOpen) return scene;

        return EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            T found = roots[i].GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    private static Canvas FindCanvasByName(Scene scene, string canvasName)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Canvas[] canvases = roots[i].GetComponentsInChildren<Canvas>(true);
            for (int c = 0; c < canvases.Length; c++)
            {
                if (canvases[c].name == canvasName) return canvases[c];
            }
        }
        return null;
    }
}
