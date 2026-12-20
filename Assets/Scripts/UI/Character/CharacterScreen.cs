using BlitzyUI;
using UnityEngine;

// Màn hình Nhân vật & 6 ô Trang bị độc lập trong hệ thống UIManager (CharacterScreen.prefab).
// Được UIManager mở song song cùng InventoryScreen khi người chơi nhấn Tab hoặc Esc,
// tách rời khỏi InventoryScreen để không che khuất ChestScreen / CraftingScreen.
[RequireComponent(typeof(Canvas))]
public class CharacterScreen : BlitzyUI.Screen
{
    [Header("Character Panel References")]
    [Tooltip("Panel gốc hiển thị nội dung CharacterTopPanel (nếu để trống sẽ dùng chính GameObject này).")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Component CharacterInventoryPanel quản lý 6 ô Trang bị & tóm tắt chỉ số nhanh.")]
    [SerializeField] private CharacterInventoryPanel characterPanel;

    public static CharacterScreen Instance { get; private set; }

    public CharacterInventoryPanel CharacterPanel => characterPanel;
    public bool IsOpen => isActiveAndEnabled && (panelRoot == null || panelRoot.activeInHierarchy);

    public void ConfigureReferences(GameObject root, CharacterInventoryPanel panel)
    {
        panelRoot = root;
        characterPanel = panel;
    }

    #region Unity Lifecycle

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        ResolveReferences();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    #endregion

    #region BlitzyUI.Screen Lifecycle

    public override void OnSetup()
    {
        Instance = this;
        keepCached = true;
        ResolveReferences();
    }

    public override void OnPush(Data data)
    {
        ResolveReferences();

        if (transform.parent != null && !transform.parent.gameObject.activeSelf)
        {
            transform.parent.gameObject.SetActive(true);
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (panelRoot != null && !panelRoot.activeSelf)
        {
            panelRoot.SetActive(true);
        }

        if (characterPanel != null)
        {
            characterPanel.RefreshAll();
        }

        PushFinished();
    }

    public override void OnPop()
    {
        UITooltipManager.HideTooltipSafe();

        if (panelRoot != null && panelRoot != gameObject && panelRoot.activeSelf)
        {
            panelRoot.SetActive(false);
        }

        PopFinished();
    }

    public override void OnFocus()
    {
        Refresh();
    }

    public override void OnFocusLost()
    {
        UITooltipManager.HideTooltipSafe();
    }

    #endregion

    public void Refresh()
    {
        ResolveReferences();
        if (characterPanel != null && IsOpen)
        {
            characterPanel.RefreshAll();
        }
    }

    private void ResolveReferences()
    {
        if (characterPanel == null)
        {
            characterPanel = GetComponentInChildren<CharacterInventoryPanel>(true);
        }

        if (panelRoot == null)
        {
            panelRoot = characterPanel != null ? characterPanel.gameObject : gameObject;
        }
    }
}
