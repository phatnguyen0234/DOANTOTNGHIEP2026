using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Ô trang bị trong CharacterInventoryPanel (1 trong 6 ô: Head, Body, Boots, Ring1, Ring2, Accessory).
// Hỗ trợ kéo thả hai chiều với InventorySlotUI, hoán đổi giữa 2 ô nhẫn, highlight hợp lệ khi kéo qua và Right-click để tháo nhanh.
public class EquipmentSlotUI : MonoBehaviour,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler,
    IDropHandler
{
    [Header("Slot Configuration")]
    [SerializeField] private EquipmentSlotType slotType = EquipmentSlotType.Ring1;

    [Header("UI Bindings")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text slotLabelText;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private ItemTooltipTrigger tooltipTrigger;

    [Header("Drag-Over Highlight Colors")]
    [SerializeField] private Color normalBackgroundColor = new Color(0.22f, 0.18f, 0.14f, 0.95f);
    [SerializeField] private Color validDropHighlightColor = new Color(0.22f, 0.45f, 0.25f, 0.98f);
    [SerializeField] private Color invalidDropHighlightColor = new Color(0.48f, 0.18f, 0.18f, 0.98f);

    [Header("Empty Slot Silhouette")]
    [Tooltip("Silhouette shown when the slot is empty (e.g. a sprite from Slot Armor.png). Leave empty to show the text label instead.")]
    [SerializeField] private Sprite emptySlotSprite;
    [Tooltip("Tint applied to the empty-slot silhouette.")]
    [SerializeField] private Color emptySlotSpriteColor = new Color(0.25f, 0.12f, 0.08f, 0.55f);

    private ItemData currentItem;
    private bool isDragging;
    private bool hasCachedNormalColor;

    public EquipmentSlotType SlotType => slotType;
    public ItemData CurrentItem => currentItem;

    private void Awake()
    {
        CacheNormalColor();
    }

    public void Configure(
        EquipmentSlotType type,
        Image bg,
        Image icon,
        TMP_Text label,
        CanvasGroup group = null,
        ItemTooltipTrigger tooltip = null)
    {
        slotType = type;
        backgroundImage = bg;
        iconImage = icon;
        slotLabelText = label;
        canvasGroup = group != null ? group : GetComponent<CanvasGroup>();
        tooltipTrigger = tooltip != null ? tooltip : GetComponent<ItemTooltipTrigger>();

        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
        if (tooltipTrigger == null)
        {
            tooltipTrigger = gameObject.AddComponent<ItemTooltipTrigger>();
        }

        CacheNormalColor();
    }

    public void Refresh(ItemData equippedItem)
    {
        currentItem = equippedItem;
        ResetHighlight();

        if (slotLabelText != null)
        {
            slotLabelText.text = EquipmentSlotRules.GetDisplayName(slotType);
            // The silhouette replaces the text label when one is assigned.
            slotLabelText.gameObject.SetActive(equippedItem == null && emptySlotSprite == null);
        }

        if (iconImage != null)
        {
            iconImage.preserveAspect = true;

            if (equippedItem != null && equippedItem.Icon != null)
            {
                iconImage.sprite = equippedItem.Icon;
                iconImage.color = Color.white;
                iconImage.enabled = true;
            }
            else if (equippedItem == null && emptySlotSprite != null)
            {
                iconImage.sprite = emptySlotSprite;
                iconImage.color = emptySlotSpriteColor;
                iconImage.enabled = true;
            }
            else
            {
                iconImage.sprite = null;
                iconImage.enabled = false;
            }
        }

        if (tooltipTrigger == null)
        {
            tooltipTrigger = GetComponent<ItemTooltipTrigger>();
        }

        if (tooltipTrigger != null)
        {
            if (equippedItem != null)
            {
                tooltipTrigger.SetTooltipData(equippedItem, null);
            }
            else
            {
                tooltipTrigger.SetTooltipData(null, $"Ô trang bị: {EquipmentSlotRules.GetDisplayName(slotType)}\n<size=80%><color=#BBBBBB>Kéo thả hoặc chuột phải vào trang bị trong túi đồ để mặc.</color></size>");
            }
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right && currentItem != null)
        {
            if (EquipmentSystem.Instance != null)
            {
                EquipmentSystem.Instance.TryUnequipToInventory(slotType);
            }
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (eventData == null || !eventData.dragging || eventData.pointerDrag == null || backgroundImage == null)
        {
            return;
        }

        CacheNormalColor();
        ItemData draggedItem = ResolveDraggedItem(eventData.pointerDrag, out EquipmentSlotUI fromEquipSlot);
        if (draggedItem == null && fromEquipSlot == null)
        {
            return;
        }

        bool canAccept = CanAcceptDraggedItem(draggedItem, fromEquipSlot);
        backgroundImage.color = canAccept ? validDropHighlightColor : invalidDropHighlightColor;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        ResetHighlight();
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || currentItem == null || currentItem.Icon == null)
        {
            eventData.pointerDrag = null;
            return;
        }

        isDragging = true;
        UITooltipManager.HideTooltipSafe();

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0.5f;
            canvasGroup.blocksRaycasts = false;
        }

        if (InventoryUI.Instance != null)
        {
            InventoryUI.Instance.StartDragging(currentItem.Icon, 1, eventData);
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging) return;
        if (InventoryUI.Instance != null)
        {
            InventoryUI.Instance.OnDragging(eventData);
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!isDragging) return;
        isDragging = false;
        ResetHighlight();

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
        }

        if (InventoryUI.Instance != null)
        {
            InventoryUI.Instance.EndDragging();
        }
    }

    public void OnDrop(PointerEventData eventData)
    {
        ResetHighlight();
        if (eventData.pointerDrag == null || EquipmentSystem.Instance == null) return;

        // Thả từ ô túi đồ lên ô trang bị
        InventorySlotUI fromInvSlot = eventData.pointerDrag.GetComponentInParent<InventorySlotUI>();
        if (fromInvSlot != null && fromInvSlot.AssignedInventory != null && fromInvSlot.AssignedInventory.IsPlayerInventory)
        {
            EquipmentSystem.Instance.TryEquipFromInventory(fromInvSlot.SlotIndex, slotType);
            return;
        }

        // Thả từ ô trang bị khác sang ô này (ví dụ Ring1 <-> Ring2)
        EquipmentSlotUI fromEquipSlot = eventData.pointerDrag.GetComponentInParent<EquipmentSlotUI>();
        if (fromEquipSlot != null && fromEquipSlot != this)
        {
            EquipmentSystem.Instance.SwapEquipmentSlots(fromEquipSlot.SlotType, slotType);
        }
    }

    private void OnDisable()
    {
        ResetHighlight();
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

    private void CacheNormalColor()
    {
        if (!hasCachedNormalColor && backgroundImage != null)
        {
            normalBackgroundColor = backgroundImage.color;
            hasCachedNormalColor = true;
        }
    }

    private void ResetHighlight()
    {
        if (backgroundImage != null)
        {
            CacheNormalColor();
            backgroundImage.color = normalBackgroundColor;
        }
    }

    private static ItemData ResolveDraggedItem(GameObject pointerDrag, out EquipmentSlotUI fromEquipSlot)
    {
        fromEquipSlot = pointerDrag.GetComponentInParent<EquipmentSlotUI>();
        if (fromEquipSlot != null)
        {
            return fromEquipSlot.CurrentItem;
        }

        InventorySlotUI fromInvSlot = pointerDrag.GetComponentInParent<InventorySlotUI>();
        if (fromInvSlot != null && fromInvSlot.AssignedInventory != null && fromInvSlot.AssignedInventory.IsPlayerInventory)
        {
            Inventory inv = fromInvSlot.AssignedInventory;
            if (inv.IsValidIndex(fromInvSlot.SlotIndex))
            {
                InventorySlot slot = inv.GetSlot(fromInvSlot.SlotIndex);
                return slot != null && !slot.IsEmpty() ? slot.ItemData : null;
            }
        }

        return null;
    }

    private bool CanAcceptDraggedItem(ItemData draggedItem, EquipmentSlotUI fromEquipSlot)
    {
        if (fromEquipSlot == this) return false;
        if (draggedItem == null || draggedItem.EquipmentData == null) return false;

        bool draggedFitsHere = EquipmentSlotRules.CanEquipInSlot(draggedItem.EquipmentData.Category, slotType);
        if (!draggedFitsHere) return false;

        if (fromEquipSlot != null && currentItem != null)
        {
            return currentItem.EquipmentData != null
                && EquipmentSlotRules.CanEquipInSlot(currentItem.EquipmentData.Category, fromEquipSlot.SlotType);
        }

        return true;
    }
}
