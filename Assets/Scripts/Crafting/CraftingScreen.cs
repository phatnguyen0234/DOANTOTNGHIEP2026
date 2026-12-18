using UnityEngine;
using UnityEngine.UI;
using BlitzyUI;

// Quản lý giao diện Bàn chế tạo (CraftingScreen) trong hệ thống UIManager.
// Kế thừa BlitzyUI.Screen để đồng bộ điều hướng tập trung qua Screen Stack.
// Tự động mở túi đồ người chơi ở nửa dưới màn hình để kéo thả nguyên liệu.
// Tự động hoàn trả nguyên liệu trên lưới 3x3 về túi đồ khi đóng màn hình.
[RequireComponent(typeof(Canvas))]
public class CraftingScreen : BlitzyUI.Screen
{
    [Header("UI Panels")]
    [Tooltip("Panel chứa toàn bộ khung bàn chế tạo.")]
    [SerializeField] private GameObject craftingPanel;

    [Tooltip("Nút bấm đóng bàn chế tạo (X).")]
    [SerializeField] private Button closeButton;

    [Header("Crafting Components")]
    [Tooltip("Inventory 9 ô đại diện cho lưới 3x3.")]
    [SerializeField] private Inventory gridInventory;

    [Tooltip("InventoryUI hiển thị các ô lưới 3x3.")]
    [SerializeField] private InventoryUI gridInventoryUI;

    [Tooltip("Thành phần hiển thị và nhận sản phẩm đầu ra.")]
    [SerializeField] private CraftingOutputUI outputUI;

    public static CraftingScreen Instance { get; private set; }

    public Inventory GridInventory => gridInventory;
    public InventoryUI GridInventoryUI => gridInventoryUI;
    public bool IsOpen => craftingPanel != null ? craftingPanel.activeSelf : gameObject.activeSelf;

    #region Unity Lifecycle

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        ResolveReferences();
        RegisterEvents();
    }

    private void Update()
    {
        if (UIManager.Instance != null && UIManager.Instance.handleEscapeKey)
            return;

        // [MP-HOOK] Gate the local close shortcut and keep UI button events available.
        if (IsOpen && GameplayInputGate.CanRead && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseScreen();
        }
    }

    private void OnDestroy()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseScreen);
        }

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
        RegisterEvents();
    }

    public override void OnPush(Data data)
    {
        ResolveReferences();

        if (craftingPanel != null)
        {
            craftingPanel.SetActive(true);
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        // 1. Khởi tạo lưới 3x3 và kết nối với hệ thống CraftingSystem
        if (gridInventory != null)
        {
            gridInventory.SetAsPlayerInventory(false);
        }

        if (gridInventoryUI != null)
        {
            gridInventoryUI.Initialize();
            gridInventoryUI.RefreshAllSlots();
        }

        if (CraftingSystem.Instance != null && gridInventory != null && outputUI != null)
        {
            CraftingSystem.Instance.BindCraftingUI(gridInventory, outputUI);
        }

        // 2. Tự động mở túi đồ của người chơi bên dưới để kéo thả nguyên liệu
        if (Inventory.Instance != null && !Inventory.Instance.IsBagOpen)
        {
            Inventory.Instance.OpenBag();
        }

        PushFinished();
    }

    public override void OnPop()
    {
        // 1. Hoàn trả toàn bộ nguyên liệu dở dang trên lưới 3x3 về túi đồ người chơi
        ReturnItemsToPlayer();

        // 2. Xóa kết quả trên ô output
        if (outputUI != null)
        {
            outputUI.ClearResult();
        }

        // 3. Ngắt kết nối với CraftingSystem
        if (CraftingSystem.Instance != null && gridInventory != null)
        {
            CraftingSystem.Instance.UnbindCraftingUI(gridInventory);
        }

        if (craftingPanel != null)
        {
            craftingPanel.SetActive(false);
        }

        // 4. Đóng túi đồ người chơi nếu đang mở
        if (Inventory.Instance != null && Inventory.Instance.IsBagOpen)
        {
            Inventory.Instance.CloseBag();
        }

        PopFinished();
    }

    public override void OnFocus()
    {
    }

    public override void OnFocusLost()
    {
    }

    #endregion

    #region Internal Logic & Item Handling

    private void ResolveReferences()
    {
        if (craftingPanel == null) craftingPanel = gameObject;
        if (gridInventory == null)
        {
            gridInventory = GetComponentInChildren<Inventory>(true);
            if (gridInventory == null)
            {
                gridInventory = gameObject.AddComponent<Inventory>();
                gridInventory.SetAsPlayerInventory(false);
            }
            else if (gridInventory == Inventory.Instance)
            {
                Debug.LogError("[CraftingScreen] GridInventory accidentally bound to player Inventory.Instance! Replacing with new Inventory.");
                GameObject gridGO = new GameObject("CraftingGridInventory");
                gridInventory = gridGO.AddComponent<Inventory>();
                gridInventory.SetAsPlayerInventory(false);
            }
        }
        else if (gridInventory == Inventory.Instance)
        {
            Debug.LogError("[CraftingScreen] GridInventory accidentally bound to player Inventory.Instance! Replacing with new Inventory.");
            GameObject gridGO = new GameObject("CraftingGridInventory");
            gridInventory = gridGO.AddComponent<Inventory>();
            gridInventory.SetAsPlayerInventory(false);
        }
        else
        {
            gridInventory.SetAsPlayerInventory(false);
        }

        if (gridInventoryUI == null)
        {
            gridInventoryUI = GetComponentInChildren<InventoryUI>(true);
            if (gridInventoryUI == null)
            {
                // Create new InventoryUI if not found
                GameObject uiGO = new GameObject("CraftingGridUI");
                gridInventoryUI = uiGO.AddComponent<InventoryUI>();
            }
        }

        if (gridInventoryUI != null)
        {
            // Bind to dedicated 9-slot crafting grid BEFORE panel activation so OnEnable never falls back to Inventory.Instance
            gridInventoryUI.IsPlayerBagUI = false;
            gridInventoryUI.BindInventory(gridInventory);
        }

        if (outputUI == null) outputUI = GetComponentInChildren<CraftingOutputUI>(true);
    }

    private void RegisterEvents()
    {
        if (closeButton != null)
        {
            closeButton.onClick.RemoveListener(CloseScreen);
            closeButton.onClick.AddListener(CloseScreen);
        }
    }

    public void CloseScreen()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePopTo(ScreenIds.Crafting, include: true);
        }
        else
        {
            if (craftingPanel != null) craftingPanel.SetActive(false);
            ReturnItemsToPlayer();
            if (Inventory.Instance != null && Inventory.Instance.IsBagOpen)
            {
                Inventory.Instance.CloseBag();
            }
        }
    }

    public void ReturnItemsToPlayer()
    {
        if (gridInventory == null) return;
        Inventory playerInv = Inventory.Instance ?? FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        if (playerInv == null) return;

        ItemDropSpawner dropSpawner = FindAnyObjectByType<ItemDropSpawner>(FindObjectsInactive.Include);
        PlayerMovement playerMovement = FindAnyObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        Vector3 dropPos = playerMovement != null ? playerMovement.transform.position : Vector3.zero;

        for (int i = 0; i < gridInventory.Capacity; i++)
        {
            InventorySlot slot = gridInventory.GetSlot(i);
            if (!slot.IsEmpty())
            {
                int leftover = playerInv.AddItem(slot.ItemData, slot.Amount);
                if (leftover == 0)
                {
                    gridInventory.ClearSlot(i);
                }
                else if (dropSpawner != null)
                {
                    // Phần dư rơi ra đất nên phải xóa sạch ô lưới, nếu không vật phẩm bị nhân đôi
                    Debug.LogWarning($"[CraftingScreen] Túi đồ người chơi đã đầy! Đang rơi {leftover}x {slot.ItemData.ItemName} ra đất.");
                    ItemData leftoverItem = slot.ItemData;
                    gridInventory.ClearSlot(i);
                    dropSpawner.SpawnDrop(leftoverItem, leftover, dropPos);
                }
                else
                {
                    // Không có spawner để rơi đồ: chỉ trừ phần đã vào túi, giữ phần dư lại trong ô lưới để không mất đồ
                    Debug.LogWarning($"[CraftingScreen] Túi đồ đầy và không có ItemDropSpawner, giữ lại {leftover}x {slot.ItemData.ItemName} trong bàn chế tạo.");
                    gridInventory.RemoveItemFromSlot(i, slot.Amount - leftover);
                }
            }
        }
    }

    #endregion
}

