using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class UITooltipManager : MonoBehaviour
{
    private static UITooltipManager _instance;
    private static bool _isQuitting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _instance = null;
        _isQuitting = false;
    }

    public static UITooltipManager Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<UITooltipManager>(FindObjectsInactive.Include);
                if (_instance == null && Application.isPlaying && !_isQuitting && SceneManager.GetActiveScene().isLoaded)
                {
                    _instance = CreateRuntimeFallback();
                }
            }
            return _instance;
        }
        private set => _instance = value;
    }

    public static void HideTooltipSafe()
    {
        if (_instance != null)
        {
            _instance.HideTooltip();
        }
    }

    [Header("References")]
    public GameObject tooltipPanel;
    public TextMeshProUGUI tooltipText;

    [Header("Sorting & Layout")]
    [SerializeField] private int tooltipSortingOrder = 100;
    [SerializeField] private Vector2 cursorOffset = new Vector2(16f, -16f);
    [SerializeField] private float screenEdgeMargin = 10f;

    private RectTransform rectTransform;
    private Canvas tooltipCanvas;
    private CanvasGroup tooltipCanvasGroup;

    private void Awake()
    {
        if (_instance == null || _instance == this)
        {
            _instance = this;
        }

        InitializePanelComponents();
        HideTooltip();
    }

    private void OnApplicationQuit()
    {
        _isQuitting = true;
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    private void Update()
    {
        if (tooltipPanel != null && tooltipPanel.activeSelf)
        {
            UpdateTooltipPosition();
        }
    }

    public void ShowTooltip(string content)
    {
        if (tooltipPanel == null || tooltipText == null || string.IsNullOrEmpty(content))
        {
            HideTooltip();
            return;
        }

        if (rectTransform == null)
        {
            InitializePanelComponents();
        }

        tooltipText.text = content;
        tooltipPanel.SetActive(true);

        // Set overrideSorting sau khi active để Unity áp dụng đúng sortingOrder lên mọi BlitzyUI.Screen
        if (tooltipCanvas != null)
        {
            tooltipCanvas.overrideSorting = true;
            tooltipCanvas.sortingOrder = tooltipSortingOrder;
        }

        if (rectTransform != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            UpdateTooltipPosition();
        }
    }

    public void HideTooltip()
    {
        if (tooltipPanel != null && tooltipPanel.activeSelf)
        {
            tooltipPanel.SetActive(false);
        }
    }

    private void InitializePanelComponents()
    {
        if (tooltipPanel == null) return;

        rectTransform = tooltipPanel.GetComponent<RectTransform>();
        tooltipCanvas = tooltipPanel.GetComponent<Canvas>();
        if (tooltipCanvas == null)
        {
            tooltipCanvas = tooltipPanel.AddComponent<Canvas>();
        }

        tooltipCanvasGroup = tooltipPanel.GetComponent<CanvasGroup>();
        if (tooltipCanvasGroup == null)
        {
            tooltipCanvasGroup = tooltipPanel.AddComponent<CanvasGroup>();
        }
        tooltipCanvasGroup.blocksRaycasts = false;
        tooltipCanvasGroup.interactable = false;

        if (tooltipText != null)
        {
            tooltipText.raycastTarget = false;
        }
    }

    private void UpdateTooltipPosition()
    {
        if (rectTransform == null) return;

        Vector3 mousePos = Input.mousePosition;
        Vector2 size = rectTransform.rect.size;
        Vector3 scale = rectTransform.lossyScale;

        float boxWidth = Mathf.Abs(size.x * scale.x);
        float boxHeight = Mathf.Abs(size.y * scale.y);

        float margin = Mathf.Max(0f, screenEdgeMargin);
        float screenW = Screen.width;
        float screenH = Screen.height;

        // Mặc định hiển thị góc dưới-phải con trỏ; tự lật trái hoặc lên trên nếu tràn mép màn hình
        float boxLeft = mousePos.x + cursorOffset.x;
        if (boxLeft + boxWidth > screenW - margin)
        {
            boxLeft = mousePos.x - Mathf.Abs(cursorOffset.x) - boxWidth;
        }
        boxLeft = Mathf.Clamp(boxLeft, margin, Mathf.Max(margin, screenW - margin - boxWidth));

        float boxTop = mousePos.y + cursorOffset.y;
        float boxBottom = boxTop - boxHeight;
        if (boxBottom < margin)
        {
            boxBottom = mousePos.y + Mathf.Abs(cursorOffset.y);
        }
        boxBottom = Mathf.Clamp(boxBottom, margin, Mathf.Max(margin, screenH - margin - boxHeight));

        Vector2 pivot = rectTransform.pivot;
        float targetX = boxLeft + boxWidth * pivot.x;
        float targetY = boxBottom + boxHeight * pivot.y;
        rectTransform.position = new Vector3(targetX, targetY, rectTransform.position.z);
    }

    // Tự tạo Tooltip overlay gọn nhẹ cho các Scene chưa đặt sẵn UITooltipManager (ví dụ Mine.unity)
    private static UITooltipManager CreateRuntimeFallback()
    {
        GameObject root = new GameObject("UITooltipManager_Runtime", typeof(Canvas), typeof(CanvasScaler));
        Canvas rootCanvas = root.GetComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 100;

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panel = new GameObject(
            "TooltipPanel",
            typeof(RectTransform),
            typeof(Image),
            typeof(VerticalLayoutGroup),
            typeof(ContentSizeFitter),
            typeof(CanvasGroup));
        panel.transform.SetParent(root.transform, false);

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchorMin = new Vector2(0f, 0f);
        panelRect.anchorMax = new Vector2(0f, 0f);

        Image bg = panel.GetComponent<Image>();
        bg.color = new Color(0.11f, 0.09f, 0.07f, 0.96f);
        bg.raycastTarget = false;

        VerticalLayoutGroup layout = panel.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 8, 8);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panel.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        GameObject textObj = new GameObject("TooltipText", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        textObj.transform.SetParent(panel.transform, false);

        TextMeshProUGUI tmp = textObj.GetComponent<TextMeshProUGUI>();
        // Use the same white + dark-outline material as InventoryScreen (the default font material has a brown face).
        Material itemCountMaterial = Resources.Load<Material>("Fonts & Materials/LiberationSans SDF - ItemCount");
        if (itemCountMaterial != null) tmp.fontSharedMaterial = itemCountMaterial;
        tmp.fontSize = 16f;
        tmp.fontStyle = FontStyles.Normal;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.raycastTarget = false;

        LayoutElement textLe = textObj.GetComponent<LayoutElement>();
        textLe.preferredWidth = 340f;

        UITooltipManager manager = root.AddComponent<UITooltipManager>();
        manager.tooltipPanel = panel;
        manager.tooltipText = tmp;
        manager.InitializePanelComponents();
        manager.HideTooltip();

        return manager;
    }
}