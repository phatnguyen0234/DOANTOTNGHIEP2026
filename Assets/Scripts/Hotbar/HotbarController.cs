using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Quản lý trạng thái lựa chọn ô Hotbar và xử lý input (phím 1 đến 0, cuộn chuột).
// Cung cấp dữ liệu ô đang chọn (SelectedSlot) từ Inventory cho các hệ thống Gameplay khác sử dụng.
public class HotbarController : MonoBehaviour
{
    [Header("Dependencies")]
    [Tooltip("Tham chiếu tới Inventory chính của Player.")]
    [SerializeField] private Inventory inventory;

    [Header("Hotbar Settings")]
    [Tooltip("Số lượng ô Hotbar hiển thị.")]
    [SerializeField, Min(1)] private int hotbarSize = 10;

    // Danh sách phím tắt tương ứng cho từng slot (Index 0 -> Phím 1, Index 9 -> Phím 0)
    private static readonly KeyCode[] HotbarKeys = new KeyCode[]
    {
        KeyCode.Alpha1, // Slot 0
        KeyCode.Alpha2, // Slot 1
        KeyCode.Alpha3, // Slot 2
        KeyCode.Alpha4, // Slot 3
        KeyCode.Alpha5, // Slot 4
        KeyCode.Alpha6, // Slot 5
        KeyCode.Alpha7, // Slot 6
        KeyCode.Alpha8, // Slot 7
        KeyCode.Alpha9, // Slot 8
        KeyCode.Alpha0  // Slot 9
    };

    public int SelectedSlotIndex { get; private set; } = 0;

    // Lấy trực tiếp ô InventorySlot hiện đang được chọn từ Inventory.
    public InventorySlot SelectedSlot
    {
        get
        {
            ResolveInventory();
            if (inventory == null) return null;
            return inventory.GetSlot(SelectedSlotIndex);
        }
    }

    // Trừ vật phẩm ngay tại ô hotbar đang chọn (không trừ nhầm ô khác cùng loại như TryRemoveItem).
    // Trả về số lượng thực tế đã trừ.
    public int ConsumeSelected(int amount = 1)
    {
        ResolveInventory();
        if (inventory == null || amount <= 0) return 0;
        return inventory.RemoveItemFromSlot(SelectedSlotIndex, amount);
    }

    // Sự kiện phát ra khi chỉ số slot được chọn thay đổi.
    public event Action<int> OnSelectedSlotChanged;

    // [MP-HOOK] S2-T1: Non-destructive bridge for InventoryNetworkBridge to bind without singleton dependency.
    /// <summary>
    /// Allows InventoryNetworkBridge to explicitly set the Inventory reference (per-player).
    /// Called during network spawn on the owner's avatar.
    /// </summary>
    public void SetInventoryReference(Inventory playerInventory)
    {
        inventory = playerInventory;
        if (inventory != null)
        {
            int effectiveSize = GetEffectiveHotbarSize();
            if (effectiveSize > 0 && (SelectedSlotIndex < 0 || SelectedSlotIndex >= effectiveSize))
            {
                SelectSlot(0);
            }
        }
    }

    /// <summary>
    /// Returns true if this HotbarController is active and bound to a valid inventory.
    /// Used by InventoryNetworkBridge to verify binding before subscribing to events.
    /// </summary>
    public bool IsBoundAndActive => inventory != null && isActiveAndEnabled;

    private void Awake()
    {
        ResolveInventory();
    }

    private void Start()
    {
        ResolveInventory();

        if (inventory == null)
        {
            Debug.LogError("[HotbarController] Chưa gán tham chiếu Inventory vào Inspector!", this);
            return;
        }

        // Khởi tạo trạng thái mặc định chọn ô đầu tiên (Slot 0)
        SelectSlot(0);
    }

    private void ResolveInventory()
    {
        // [MP-HOOK] Keep an inventory explicitly bound via SetInventoryReference (local owner's avatar).
        if (inventory != null && inventory.IsPlayerInventory && inventory.isActiveAndEnabled) return;

        if (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory)
        {
            inventory = Inventory.Instance;
        }
        else if (inventory == null)
        {
            inventory = FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        }
    }

    private void Update()
    {
        // Đang mở màn hình UI khác (túi đồ, rương, shop, câu cá...) thì hotbar bị ẩn -> không nhận phím số/cuộn chuột
        // [MP-HOOK] Guard polled hotbar shortcuts while preserving UI selection and state sync.
        if (!GameplayInputGate.CanRead || IsInputBlockedByUI()) return;

        HandleKeyboardInput();
        HandleScrollInput();
    }

    private bool IsInputBlockedByUI()
    {
        if (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.HasActiveScreens) return true;
        if (Inventory.Instance != null && Inventory.Instance.IsBagOpen) return true;
        return false;
    }

    // Cuộn chuột để đổi ô: cuộn xuống -> ô kế tiếp, cuộn lên -> ô trước, quay vòng ở hai đầu
    private void HandleScrollInput()
    {
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scroll, 0f)) return;

        // Chuột đang nằm trên UI (vd. danh sách cuộn) thì nhường cho UI
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        int effectiveSize = GetEffectiveHotbarSize();
        if (effectiveSize <= 0) return;

        int step = scroll < 0f ? 1 : -1;
        int next = ((SelectedSlotIndex + step) % effectiveSize + effectiveSize) % effectiveSize;
        SelectSlot(next);
    }

    // Duyệt qua danh sách phím số để chuyển đổi slot
    private void HandleKeyboardInput()
    {
        int effectiveSize = GetEffectiveHotbarSize();
        int maxKeysToCheck = Mathf.Min(HotbarKeys.Length, effectiveSize);

        for (int i = 0; i < maxKeysToCheck; i++)
        {
            if (Input.GetKeyDown(HotbarKeys[i]))
            {
                SelectSlot(i);
                break;
            }
        }
    }

    // Chọn một slot theo index chỉ định.
    public void SelectSlot(int index)
    {
        int effectiveSize = GetEffectiveHotbarSize();

        // Không cho phép index âm hoặc vượt quá số slot thực tế
        if (index < 0 || index >= effectiveSize)
        {
            return;
        }

        // Nếu chọn đúng ô đang active thì không cần phát lại event
        if (index == SelectedSlotIndex && SelectedSlotIndex != -1)
        {
            return;
        }

        SelectedSlotIndex = index;
        OnSelectedSlotChanged?.Invoke(SelectedSlotIndex);
    }

    // Tính toán số lượng slot thực tế khả dụng của Hotbar
    public int GetEffectiveHotbarSize()
    {
        ResolveInventory();
        if (inventory == null) return hotbarSize;
        return Mathf.Min(hotbarSize, inventory.Capacity);
    }
}
