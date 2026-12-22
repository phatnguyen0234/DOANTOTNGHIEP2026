using System.Collections.Generic;
using UnityEngine;

// Quản lý toàn bộ giao diện thanh Hotbar, tự động đồng bộ theo dữ liệu từ Inventory và HotbarController.
public class HotbarUI : MonoBehaviour
{
    [Header("Dependencies")]
    [Tooltip("Tham chiếu tới Component Inventory chính.")]
    [SerializeField] private Inventory inventory;

    [Tooltip("Tham chiếu tới Component HotbarController.")]
    [SerializeField] private HotbarController hotbarController;

    [Header("UI Configuration")]
    [Tooltip("Transform chứa các ô slot của Hotbar (Horizontal Layout Group).")]
    [SerializeField] private Transform slotContainer;

    [Tooltip("Prefab của ô HotbarSlotUI.")]
    [SerializeField] private HotbarSlotUI slotPrefab;

    [Tooltip("Số lượng ô Hotbar.")]
    [SerializeField, Min(1)] private int hotbarSize = 10;

    private readonly List<HotbarSlotUI> slotUIList = new List<HotbarSlotUI>();
    private bool isInitialized = false;

    #region Unity Lifecycle

    private void Awake()
    {
        ResolveDependencies();
    }

    private void Start()
    {
        Initialize();
    }

    private void OnEnable()
    {
        ResolveDependencies();
        SubscribeEvents();

        if (isInitialized)
        {
            RefreshAllSlots();
            if (hotbarController != null)
            {
                RefreshSelection(hotbarController.SelectedSlotIndex);
            }
        }
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void Update()
    {
        // [MP-HOOK] Rebind if active player Inventory or HotbarController changed after Play Solo spawn.
        if (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory && inventory != Inventory.Instance)
        {
            RebindDependencies();
        }
        else if (hotbarController == null || !hotbarController.isActiveAndEnabled)
        {
            HotbarController activeController = FindAnyObjectByType<HotbarController>(FindObjectsInactive.Include);
            if (activeController != null && activeController != hotbarController)
            {
                RebindDependencies();
            }
        }
    }

    private void RebindDependencies()
    {
        UnsubscribeEvents();
        ResolveDependencies();
        if (!isInitialized)
        {
            Initialize();
        }
        else
        {
            SubscribeEvents();
            RefreshAllSlots();
            if (hotbarController != null)
            {
                RefreshSelection(hotbarController.SelectedSlotIndex);
            }
        }
    }

    private void ResolveDependencies()
    {
        if (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory)
        {
            if (inventory != null && inventory != Inventory.Instance)
            {
                inventory.OnInventoryChanged -= RefreshAllSlots;
            }
            inventory = Inventory.Instance;
        }
        else if (inventory == null)
        {
            inventory = FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        }

        if (hotbarController == null || !hotbarController.isActiveAndEnabled)
        {
            hotbarController = FindAnyObjectByType<HotbarController>(FindObjectsInactive.Include);
        }
    }

    #endregion

    #region Event Subscription

    private void SubscribeEvents()
    {
        ResolveDependencies();

        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
            inventory.OnInventoryChanged += RefreshAllSlots;
        }

        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= RefreshSelection;
            hotbarController.OnSelectedSlotChanged += RefreshSelection;
        }

        BlitzyUI.UIManager.OnAnyScreenActiveChanged -= HandleAnyScreenActiveChanged;
        BlitzyUI.UIManager.OnAnyScreenActiveChanged += HandleAnyScreenActiveChanged;

        if (BlitzyUI.UIManager.Instance != null)
        {
            HandleAnyScreenActiveChanged(BlitzyUI.UIManager.Instance.HasActiveScreens);
        }
    }

    private void UnsubscribeEvents()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
        }

        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= RefreshSelection;
        }

        BlitzyUI.UIManager.OnAnyScreenActiveChanged -= HandleAnyScreenActiveChanged;
    }

    [Tooltip("CanvasGroup điều khiển hiển thị/mờ của Hotbar (tự động thêm nếu để trống).")]
    [SerializeField] private CanvasGroup hotbarCanvasGroup;

    private void HandleAnyScreenActiveChanged(bool isAnyScreenActive)
    {
        // Ẩn/hiện qua CanvasGroup thay vì SetActive(false) để không bị ngắt sự kiện OnDisable
        if (hotbarCanvasGroup == null)
        {
            hotbarCanvasGroup = GetComponent<CanvasGroup>();
            if (hotbarCanvasGroup == null)
            {
                hotbarCanvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        if (hotbarCanvasGroup != null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            float previousAlpha = hotbarCanvasGroup.alpha;
#endif
            hotbarCanvasGroup.alpha = isAnyScreenActive ? 0f : 1f;
            hotbarCanvasGroup.interactable = !isAnyScreenActive;
            hotbarCanvasGroup.blocksRaycasts = !isAnyScreenActive;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (MineDoorTrace.IsCapturing)
                MineDoorTrace.Record($"HOTBAR_VISIBILITY object={name} group={hotbarCanvasGroup.name} " +
                    $"alpha={previousAlpha:F2}->{hotbarCanvasGroup.alpha:F2} screenActive={isAnyScreenActive} " +
                    $"slot={hotbarController?.SelectedSlotIndex} caller={MineDoorTrace.Caller()} {MineDoorTrace.State()}");
#endif
        }
    }

    #endregion

    #region Initialization & Creation

    // Khởi tạo danh sách các ô Slot UI theo đúng số lượng hiệu dụng
    public void Initialize()
    {
        if (isInitialized) return;

        ResolveDependencies();

        if (inventory == null)
        {
            Debug.LogWarning("[HotbarUI] Đang chờ Inventory được khởi tạo...", this);
            return;
        }

        if (hotbarController == null)
        {
            Debug.LogWarning("[HotbarUI] Đang chờ HotbarController được khởi tạo...", this);
            return;
        }

        if (slotContainer == null || slotPrefab == null)
        {
            Debug.LogError("[HotbarUI] Chưa gán Slot Container hoặc Slot Prefab vào Inspector!", this);
            return;
        }

        CreateSlots();
        isInitialized = true;

        SubscribeEvents();
        RefreshAllSlots();
        RefreshSelection(hotbarController.SelectedSlotIndex);
    }

    // Xóa slot cũ (nếu có) và sinh các ô HotbarSlotUI mới
    private void CreateSlots()
    {
        foreach (Transform child in slotContainer)
        {
            Destroy(child.gameObject);
        }

        slotUIList.Clear();

        int count = Mathf.Min(hotbarSize, inventory.Capacity);

        for (int i = 0; i < count; i++)
        {
            HotbarSlotUI slotUI = Instantiate(slotPrefab, slotContainer);
            slotUI.gameObject.SetActive(true);
            slotUI.enabled = true;
            slotUI.EnsureActive();

            slotUI.Setup(i);
            slotUIList.Add(slotUI);
        }
    }

    #endregion

    #region UI Refresh

    // Cập nhật lại Icon và số lượng của tất cả các ô Hotbar từ 10 slot đầu của Inventory
    public void RefreshAllSlots()
    {
        if (inventory == null || slotUIList == null || slotUIList.Count == 0)
            return;

        for (int i = 0; i < slotUIList.Count; i++)
        {
            if (i < inventory.Capacity)
            {
                InventorySlot slotData = inventory.GetSlot(i);
                slotUIList[i].Refresh(slotData);
            }
        }
    }

    // Cập nhật trạng thái viền sáng ActiveImage cho ô đang được chọn
    public void RefreshSelection(int selectedIndex)
    {
        if (slotUIList == null) return;

        for (int i = 0; i < slotUIList.Count; i++)
        {
            slotUIList[i].SetSelected(i == selectedIndex);
        }
    }

    #endregion
}
