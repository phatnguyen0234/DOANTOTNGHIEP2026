using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Đại diện cho thành phần hiển thị giao diện UI của một ô Inventory đơn lẻ.
// Hỗ trợ sự kiện Kéo Thả (Drag & Drop) và bắt Raycast con trỏ chuột.
// Tự động kiểm tra raycastTarget, CanvasGroup, EventSystem để gỡ lỗi khi không tương tác được.
public class InventorySlotUI : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    [Header("UI Component Bindings")]
    [Tooltip("Image nền của ô Slot (Background) - LUÔN LUÔN Active và Enabled.")]
    [SerializeField] private Image backgroundImage;

    [Tooltip("Image hiển thị Icon của Item.")]
    [SerializeField] private Image iconImage;

    [Tooltip("TextMeshProUGUI hiển thị số lượng Stack của Item.")]
    [SerializeField] private TextMeshProUGUI amountText;

    [Tooltip("Đối tượng trực quan hiển thị khi ô đang rỗng (tùy chọn).")]
    [SerializeField] private GameObject emptyStateVisual;

    [Header("Drag & Drop Settings")]
    [Tooltip("CanvasGroup điều khiển độ mờ khi đang kéo (tự động thêm nếu chưa có).")]
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("Debug Settings")]
    [Tooltip("Bật log chi tiết cho các sự kiện con trỏ và kéo thả của ô này.")]
    [SerializeField] private bool enableDebugLogs = true;

    private int slotIndex = -1;
    private InventoryUI parentUI;
    private Inventory assignedInventory;
    private bool isDragging = false;
    private Image slotBackgroundImage;

    [SerializeField] private Image qualityStarImage;
    [SerializeField] private Sprite silverStarSprite;
    [SerializeField] private Sprite goldStarSprite;
    [SerializeField] private Sprite iridiumStarSprite;
    [SerializeField] private ItemTooltipTrigger tooltipTrigger;

    public int SlotIndex => slotIndex;
    public Image BackgroundImage => backgroundImage;
    public Image IconImage => iconImage;
    public TextMeshProUGUI AmountText => amountText;

    public Inventory AssignedInventory
    {
        get
        {
            if (assignedInventory != null) return assignedInventory;
            if (parentUI != null && parentUI.Inventory != null) return parentUI.Inventory;
            parentUI = GetComponentInParent<InventoryUI>();
            return parentUI != null ? parentUI.Inventory : Inventory.Instance;
        }
    }

    private void Awake()
    {
        ValidateAndResolveReferences();
        EnsureActive();
    }

    private void OnEnable()
    {
        EnsureActive();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ValidateAndResolveReferences();
    }
#endif

    // Xác thực và tự động liên kết (Auto-resolve) các component con theo Hierarchy
    public void ValidateAndResolveReferences()
    {
        if (backgroundImage == null)
        {
            Transform bgTrans = transform.Find("Background");
            if (bgTrans != null) backgroundImage = bgTrans.GetComponent<Image>();
        }

        if (iconImage == null)
        {
            Transform iconTrans = transform.Find("Icon");
            if (iconTrans != null) iconImage = iconTrans.GetComponent<Image>();
        }

        if (amountText == null)
        {
            Transform countTrans = transform.Find("AmountText") ?? transform.Find("Count") ?? transform.Find("Text");
            if (countTrans != null) amountText = countTrans.GetComponent<TextMeshProUGUI>();
        }

        if (emptyStateVisual == null)
        {
            Transform emptyTrans = transform.Find("EmptyVisual") ?? transform.Find("EmptyState");
            if (emptyTrans != null) emptyStateVisual = emptyTrans.gameObject;
        }

        if (iconImage != null && backgroundImage != null && iconImage == backgroundImage)
        {
            Debug.LogError($"[InventorySlotUI] CẢNH BÁO BINDING: '{gameObject.name}' có iconImage trùng với backgroundImage!", this);
        }

        if(qualityStarImage == null)
        {
            Transform startTrans = transform.Find("CropQuality");
            if (startTrans != null) qualityStarImage = startTrans.GetComponent<Image>();
        }
    }

    private void OnDisable()
    {
        if (isDragging)
        {
            isDragging = false;
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.blocksRaycasts = true;
            }
        }
    }

    // Thiết lập chỉ số slot và tham chiếu tới InventoryUI cha.
    public void Setup(int index, InventoryUI ui = null)
    {
        slotIndex = index;
        parentUI = ui != null ? ui : GetComponentInParent<InventoryUI>();
        assignedInventory = parentUI != null ? parentUI.Inventory : null;
        ValidateAndResolveReferences();
        EnsureActive();
    }

    // Thiết lập chỉ số slot và gắn kết trực tiếp với Inventory (dùng cho ChestUI hoặc các container khác).
    public void Setup(int index, Inventory inventory, InventoryUI ui = null)
    {
        slotIndex = index;
        assignedInventory = inventory;
        parentUI = ui != null ? ui : GetComponentInParent<InventoryUI>();
        ValidateAndResolveReferences();
        EnsureActive();
    }

    // Đảm bảo GameObject này và các thành phần con luôn luôn Active, Enabled và không bị ẩn alpha.
    public void EnsureActive()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (!enabled)
        {
            enabled = true;
        }

        // Đảm bảo Background luôn Active và Enabled
        if (backgroundImage != null)
        {
            if (!backgroundImage.gameObject.activeSelf) backgroundImage.gameObject.SetActive(true);
            if (!backgroundImage.enabled) backgroundImage.enabled = true;
            backgroundImage.raycastTarget = true;
        }

        // Đảm bảo có Image trên chính ô Slot để bắt được Raycast (tự bổ sung Image trong suốt nếu thiếu)
        slotBackgroundImage = GetComponent<Image>();
        if (slotBackgroundImage == null && backgroundImage == null)
        {
            slotBackgroundImage = gameObject.AddComponent<Image>();
            slotBackgroundImage.color = Color.clear;
        }
        if (slotBackgroundImage != null)
        {
            if (!slotBackgroundImage.enabled) slotBackgroundImage.enabled = true;
            slotBackgroundImage.raycastTarget = true;
        }

        // BẮT BUỘC: canvasGroup phải thuộc chính GameObject của ô Slot này, không trỏ nhầm sang Parent/Panel
        if (canvasGroup == null || canvasGroup.gameObject != gameObject)
        {
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        if (canvasGroup != null && !isDragging)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = true;
        }

        // Tự động kiểm tra CanvasGroup cha để bỏ chặn Raycast nếu bị tắt nhầm trên Panel
        CanvasGroup parentCG = GetComponentInParent<CanvasGroup>();
        if (parentCG != null && parentCG.gameObject != gameObject && !parentCG.blocksRaycasts && !isDragging)
        {
            Debug.LogWarning($"[InventorySlotUI] CanvasGroup cha trên '{parentCG.gameObject.name}' đang bị tắt blocksRaycasts! Tự động kích hoạt lại raycast.", this);
            parentCG.blocksRaycasts = true;
            parentCG.interactable = true;
        }

        // Tự động kiểm tra GraphicRaycaster trên Canvas chứa ô slot
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null && parentCanvas.GetComponent<GraphicRaycaster>() == null)
        {
            Debug.LogWarning($"[InventorySlotUI] Canvas chứa ô slot ({parentCanvas.gameObject.name}) thiếu GraphicRaycaster! Tự động thêm...", this);
            parentCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }

        if (iconImage != null)
        {
            if (!iconImage.gameObject.activeSelf) iconImage.gameObject.SetActive(true);
            if (!iconImage.enabled) iconImage.enabled = true;
            // Bật raycastTarget trên iconImage để chuột chạm vào icon luôn phát hiện được sự kiện Raycast & Kéo thả
            iconImage.raycastTarget = true;
            // An Image without a sprite renders as an opaque quad and would hide the slot background.
            iconImage.color = iconImage.sprite != null ? Color.white : Color.clear;
        }

        if (amountText != null)
        {
            if (!amountText.gameObject.activeSelf) amountText.gameObject.SetActive(true);
            if (!amountText.enabled) amountText.enabled = true;
            amountText.raycastTarget = false;
        }

        if (emptyStateVisual != null && !emptyStateVisual.activeSelf)
        {
            emptyStateVisual.SetActive(true);
        }

        if (tooltipTrigger == null)
        {
            tooltipTrigger = GetComponent<ItemTooltipTrigger>();
            if (tooltipTrigger == null)
            {
                tooltipTrigger = gameObject.AddComponent<ItemTooltipTrigger>();
            }
        }
    }

    // Cập nhật hiển thị giao diện dựa trên dữ liệu hiện tại của InventorySlot.
    // Tuyệt đối không tắt (SetActive false hoặc enabled false) bất kỳ GameObject/Component nào.
    public void Refresh(InventorySlot slot)
    {
        EnsureActive();

        // TRƯỜNG HỢP 1: Ô RỖNG (Empty Slot / Không có vật phẩm)
        if (slot == null || slot.IsEmpty())
        {
            if (iconImage != null)
            {
                iconImage.sprite = null;
                iconImage.color = Color.clear;
            }

            if (amountText != null)
            {
                amountText.text = string.Empty;
            }

            if(qualityStarImage != null)
            {
                qualityStarImage.gameObject.SetActive(false);
            }

            if (tooltipTrigger != null)
            {
                tooltipTrigger.SetTooltipData(null, null);
            }
            return;
        }

        // TRƯỜNG HỢP 2: Ô CÓ CHỨA ITEM (Có dữ liệu)
        if (iconImage != null)
        {
            iconImage.sprite = slot.ItemData != null ? slot.ItemData.Icon : null;
            iconImage.color = iconImage.sprite != null ? Color.white : Color.clear;
        }

        if (amountText != null)
        {
            amountText.text = slot.Amount > 1 ? slot.Amount.ToString() : string.Empty;
        }

        if (qualityStarImage != null)
        {
            qualityStarImage.gameObject.SetActive(false);
        }

        if (tooltipTrigger != null)
        {
            tooltipTrigger.SetTooltipData(slot.ItemData, null);
        }
    }

    #region Pointer & Raycast Event Handlers

    public void OnPointerDown(PointerEventData eventData)
    {
        if (EventSystem.current == null)
        {
            Debug.LogError($"[InventorySlotUI] <color=red>KHÔNG TÌM THẤY EventSystem trong Scene!</color> Hãy tạo GameObject EventSystem trong Hierarchy (GameObject > UI > Event System).", this);
            return;
        }

        if (enableDebugLogs)
        {
            string hitObjName = eventData.pointerCurrentRaycast.gameObject != null ? eventData.pointerCurrentRaycast.gameObject.name : "None";
            Debug.Log($"<color=cyan>[InventorySlotUI] [OnPointerDown] Slot Index: {slotIndex} | Hit Object: {hitObjName} | Position: {eventData.position}</color>", this);
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (isShiftHeld && ChestUI.Instance != null && ChestUI.Instance.IsOpen)
            {
                ChestUI.Instance.HandleQuickTransfer(this);
                return;
            }
        }

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            if (CanQuickEquipFromSlot())
            {
                Inventory inv = AssignedInventory;
                if (inv != null && inv.IsPlayerInventory && inv.IsValidIndex(slotIndex))
                {
                    InventorySlot slot = inv.GetSlot(slotIndex);
                    if (slot != null && !slot.IsEmpty() && slot.ItemData != null && slot.ItemData.EquipmentData != null && EquipmentSystem.Instance != null)
                    {
                        EquipmentSystem.Instance.TryEquipFromInventory(slotIndex);
                        return;
                    }
                }
            }
        }

        if (enableDebugLogs)
        {
            Debug.Log($"<color=lime>[InventorySlotUI] [OnPointerClick] Slot Index: {slotIndex}</color>", this);
        }
    }

    // Chỉ cho phép chuột phải mặc nhanh trang bị khi đang mở CharacterScreen (Tab/Esc)
    // và không có Rương / Cửa hàng / Chế tạo / Sách công thức đang mở
    private static bool CanQuickEquipFromSlot()
    {
        if (ChestUI.Instance != null && ChestUI.Instance.IsOpen)
        {
            return false;
        }

        BlitzyUI.UIManager uiManager = BlitzyUI.UIManager.Instance;
        if (uiManager == null)
        {
            return true;
        }

        return uiManager.GetScreen(BlitzyUI.ScreenIds.Character) != null
            && uiManager.GetScreen(BlitzyUI.ScreenIds.Chest) == null
            && uiManager.GetScreen(BlitzyUI.ScreenIds.Shop) == null
            && uiManager.GetScreen(BlitzyUI.ScreenIds.Crafting) == null
            && uiManager.GetScreen(BlitzyUI.ScreenIds.DataBook) == null;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"<color=grey>[InventorySlotUI] [OnPointerEnter] Chuột đi vào Slot Index: {slotIndex}</color>", this);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (enableDebugLogs)
        {
            Debug.Log($"<color=grey>[InventorySlotUI] [OnPointerExit] Chuột rời khỏi Slot Index: {slotIndex}</color>", this);
        }
    }

    #endregion

    #region Drag & Drop Handlers

    //public void OnBeginDrag(PointerEventData eventData)
    //{
    //    Inventory inv = AssignedInventory;
    //    bool hasItem = inv != null && inv.IsValidIndex(slotIndex) && !inv.GetSlot(slotIndex).IsEmpty();

    //    if (enableDebugLogs)
    //    {
    //        Debug.Log($"<color=yellow>[InventorySlotUI] [OnBeginDrag] Bắt đầu kéo Slot Index: {slotIndex} | HasItem: {hasItem} | Inventory: {(inv != null ? inv.name : "NULL")}</color>", this);
    //    }

    //    // Không cho phép kéo nếu ô đang rỗng hoặc không có Inventory
    //    if (!hasItem)
    //    {
    //        eventData.pointerDrag = null;
    //        return;
    //    }

    //    isDragging = true;

    //    EnsureActive();

    //    if (canvasGroup != null)
    //    {
    //        canvasGroup.alpha = 0.5f;
    //        canvasGroup.blocksRaycasts = false;
    //    }

    //    InventorySlot slot = inv.GetSlot(slotIndex);
    //    if (slot != null && slot.ItemData != null)
    //    {
    //        if (InventoryUI.Instance != null)
    //        {
    //            InventoryUI.Instance.StartDragging(slot.ItemData.Icon, eventData);
    //        }
    //        else if (parentUI != null)
    //        {
    //            parentUI.StartDragging(slot.ItemData.Icon, eventData);
    //        }
    //    }
    //}

    //public void OnDrag(PointerEventData eventData)
    //{
    //    if (!isDragging) return;

    //    if (InventoryUI.Instance != null)
    //    {
    //        InventoryUI.Instance.OnDragging(eventData);
    //    }
    //    else if (parentUI != null)
    //    {
    //        parentUI.OnDragging(eventData);
    //    }
    //}

    //public void OnEndDrag(PointerEventData eventData)
    //{
    //    if (enableDebugLogs)
    //    {
    //        string dropTarget = eventData.pointerCurrentRaycast.gameObject != null ? eventData.pointerCurrentRaycast.gameObject.name : "None (ra ngoài UI)";
    //        Debug.Log($"<color=yellow>[InventorySlotUI] [OnEndDrag] Kết thúc kéo Slot Index: {slotIndex} | Thả tại: {dropTarget}</color>", this);
    //    }

    //    isDragging = false;

    //    EnsureActive();

    //    if (canvasGroup != null)
    //    {
    //        canvasGroup.alpha = 1f;
    //        canvasGroup.blocksRaycasts = true;
    //    }

    //    if (InventoryUI.Instance != null)
    //    {
    //        InventoryUI.Instance.EndDragging();
    //    }
    //    else if (parentUI != null)
    //    {
    //        parentUI.EndDragging();
    //    }

    //    if (parentUI != null)
    //    {
    //        parentUI.RefreshAllSlots();
    //    }
    //    if (ChestUI.Instance != null && ChestUI.Instance.IsOpen)
    //    {
    //        ChestUI.Instance.RefreshSlots();
    //    }
    //}

    // Xử lý sự kiện thả vật phẩm (OnDrop) hỗ trợ cả nội bộ kho lẫn chuyển giao liên kho (Túi đồ <-> Rương)

    public void OnBeginDrag(PointerEventData eventData)
    {
        Inventory inv = AssignedInventory;
        bool hasItem = inv != null && inv.IsValidIndex(slotIndex) && !inv.GetSlot(slotIndex).IsEmpty();

        if (!hasItem)
        {
            eventData.pointerDrag = null;
            return;
        }

        isDragging = true;
        EnsureActive();
        UITooltipManager.HideTooltipSafe();

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0.5f;
            canvasGroup.blocksRaycasts = false;
        }

        InventorySlot slot = inv.GetSlot(slotIndex);
        if (slot != null && slot.ItemData != null && parentUI != null)
        {
            int dragAmount = slot.Amount;
            bool isRightClick = eventData.button == PointerEventData.InputButton.Right;
            bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (isRightClick)
            {
                dragAmount = Mathf.Max(1, slot.Amount / 2);
            }
            else if (isShiftHeld)
            {
                dragAmount = 1;
            }

            parentUI.StartDragging(slot.ItemData.Icon, dragAmount, eventData);
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging) return;

        if (parentUI != null)
        {
            parentUI.OnDragging(eventData);
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
        EnsureActive();

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
        }

        if (parentUI != null)
        {
            parentUI.EndDragging();
            parentUI.RefreshAllSlots();
        }
    }

    //public void OnDrop(PointerEventData eventData)
    //{
    //    if (eventData.pointerDrag == null) return;

    //    InventorySlotUI fromSlotUI = eventData.pointerDrag.GetComponentInParent<InventorySlotUI>();

    //    if (fromSlotUI != null && fromSlotUI != this)
    //    {
    //        Inventory fromInv = fromSlotUI.AssignedInventory;
    //        Inventory toInv = this.AssignedInventory;

    //        if (fromInv != null && toInv != null)
    //        {
    //            if (enableDebugLogs)
    //            {
    //                Debug.Log($"<color=green>[InventorySlotUI] [OnDrop] Thả từ {fromInv.name} [Slot {fromSlotUI.SlotIndex}] -> {toInv.name} [Slot {this.SlotIndex}]</color>", this);
    //            }

    //            InventoryTransferHelper.TransferBetweenSlots(fromInv, fromSlotUI.SlotIndex, toInv, this.SlotIndex);
    //        }
    //    }
    //}

    public void OnDrop(PointerEventData eventData)
    {
        if (eventData.pointerDrag == null) return;

        // Thả từ ô trang bị (EquipmentSlotUI) về ô túi đồ này
        EquipmentSlotUI fromEquipSlot = eventData.pointerDrag.GetComponentInParent<EquipmentSlotUI>();
        if (fromEquipSlot != null && AssignedInventory != null && AssignedInventory.IsPlayerInventory && EquipmentSystem.Instance != null)
        {
            EquipmentSystem.Instance.TryUnequipToInventory(fromEquipSlot.SlotType, this.SlotIndex);
            return;
        }

        InventorySlotUI fromSlotUI = eventData.pointerDrag.GetComponentInParent<InventorySlotUI>();

        if (fromSlotUI != null && fromSlotUI != this)
        {
            Inventory fromInv = fromSlotUI.AssignedInventory;
            Inventory toInv = this.AssignedInventory;

            if (fromInv != null && toInv != null)
            {
                bool isRightClick = eventData.button == PointerEventData.InputButton.Right;
                bool isShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

                if (isRightClick)
                {
                    InventoryTransferHelper.TransferHalf(fromInv, fromSlotUI.SlotIndex, toInv, this.SlotIndex);
                }
                else if (isShiftHeld)
                {
                    InventoryTransferHelper.TransferOne(fromInv, fromSlotUI.SlotIndex, toInv, this.SlotIndex);
                }
                else
                {
                    InventoryTransferHelper.TransferBetweenSlots(fromInv, fromSlotUI.SlotIndex, toInv, this.SlotIndex);
                }

                if (enableDebugLogs)
                {
                    string action = isRightClick ? "HALF" : (isShiftHeld ? "ONE" : "ALL");
                    Debug.Log($"<color=green>[InventorySlotUI] [OnDrop] Thả {action} từ {fromInv.name} [Slot {fromSlotUI.SlotIndex}] -> {toInv.name} [Slot {this.SlotIndex}]</color>", this);
                }
            }
        }
    }

    #endregion
}
