using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Ô trang bị trong CharacterInventoryPanel (1 trong 6 ô: Head, Body, Boots, Ring1, Ring2, Accessory).
// Hỗ trợ kéo thả hai chiều với InventorySlotUI, hoán đổi giữa 2 ô nhẫn và Right-click để tháo nhanh.
public class EquipmentSlotUI : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
{
    [Header("Slot Configuration")]
    [SerializeField] private EquipmentSlotType slotType = EquipmentSlotType.Ring1;

    [Header("UI Bindings")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text slotLabelText;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private ItemTooltipTrigger tooltipTrigger;

    private ItemData currentItem;
    private bool isDragging;

    public EquipmentSlotType SlotType => slotType;
    public ItemData CurrentItem => currentItem;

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
    }

    public void Refresh(ItemData equippedItem)
    {
        currentItem = equippedItem;

        if (slotLabelText != null)
        {
            slotLabelText.text = EquipmentSlotRules.GetDisplayName(slotType);
            slotLabelText.gameObject.SetActive(equippedItem == null);
        }

        if (iconImage != null)
        {
            if (equippedItem != null && equippedItem.Icon != null)
            {
                iconImage.sprite = equippedItem.Icon;
                iconImage.color = Color.white;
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

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (currentItem == null || currentItem.Icon == null)
        {
            eventData.pointerDrag = null;
            return;
        }

        isDragging = true;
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
}
