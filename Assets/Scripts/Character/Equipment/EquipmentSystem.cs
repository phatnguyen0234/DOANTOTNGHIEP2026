using System;
using System.Collections.Generic;
using UnityEngine;

// Quản lý 6 ô trang bị cố định (Head, Body, Boots, Ring1, Ring2, Accessory) gắn trên Player DontDestroyOnLoad.
// Đảm bảo mọi thao tác mặc/tháo/hoán đổi với Inventory đều theo nguyên tắc Atomic (không mất đồ khi túi đầy).
public class EquipmentSystem : MonoBehaviour
{
    public static EquipmentSystem Instance { get; private set; }

    [Header("Dependencies")]
    [SerializeField] private Inventory playerInventory;

    public event Action<EquipmentSlotType, ItemData, ItemData> OnEquipmentChanged;
    public event Action OnEquipmentReloaded;
    public event Action<string> OnEquipmentActionFailed;

    private readonly Dictionary<EquipmentSlotType, ItemData> equippedItems = new Dictionary<EquipmentSlotType, ItemData>();

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(this);
            return;
        }

        EnsureSlotsInitialized();
        ResolveInventory();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void BindInventory(Inventory inventory)
    {
        playerInventory = inventory;
    }

    public ItemData GetEquippedItem(EquipmentSlotType slotType)
    {
        EnsureSlotsInitialized();
        return equippedItems.TryGetValue(slotType, out ItemData item) ? item : null;
    }

    public IReadOnlyDictionary<EquipmentSlotType, ItemData> GetAllEquipped()
    {
        EnsureSlotsInitialized();
        return equippedItems;
    }

    public bool CanEquipItem(ItemData item, EquipmentSlotType slotType)
    {
        if (item == null || item.EquipmentData == null) return false;
        return EquipmentSlotRules.CanEquipInSlot(item.EquipmentData.Category, slotType);
    }

    public bool TryFindBestSlot(ItemData item, out EquipmentSlotType bestSlot)
    {
        EnsureSlotsInitialized();
        bestSlot = EquipmentSlotType.Accessory;

        if (item == null || item.EquipmentData == null)
        {
            return false;
        }

        EquipmentCategory category = item.EquipmentData.Category;

        // Nếu là nhẫn: ưu tiên ô trống trước (Ring1 -> Ring2), nếu cả 2 đầy thì chọn Ring1
        if (category == EquipmentCategory.Ring)
        {
            if (equippedItems[EquipmentSlotType.Ring1] == null)
            {
                bestSlot = EquipmentSlotType.Ring1;
                return true;
            }
            if (equippedItems[EquipmentSlotType.Ring2] == null)
            {
                bestSlot = EquipmentSlotType.Ring2;
                return true;
            }
            bestSlot = EquipmentSlotType.Ring1;
            return true;
        }

        for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
        {
            EquipmentSlotType candidate = EquipmentSlotRules.AllSlots[i];
            if (EquipmentSlotRules.CanEquipInSlot(category, candidate))
            {
                bestSlot = candidate;
                return true;
            }
        }

        return false;
    }

    // Mặc trang bị trực tiếp (dùng cho test / khởi tạo nhanh không qua túi đồ). Trả về item cũ nếu có.
    public bool TryEquipDirect(ItemData item, EquipmentSlotType slotType, out ItemData previousItem)
    {
        EnsureSlotsInitialized();
        previousItem = null;

        if (!CanEquipItem(item, slotType))
        {
            return false;
        }

        previousItem = equippedItems[slotType];
        equippedItems[slotType] = item;
        OnEquipmentChanged?.Invoke(slotType, previousItem, item);
        return true;
    }

    // Tháo trang bị trực tiếp không đẩy vào Inventory (dùng cho test / reset).
    public bool TryUnequipDirect(EquipmentSlotType slotType, out ItemData removedItem)
    {
        EnsureSlotsInitialized();
        removedItem = equippedItems[slotType];
        if (removedItem == null)
        {
            return false;
        }

        equippedItems[slotType] = null;
        OnEquipmentChanged?.Invoke(slotType, removedItem, null);
        return true;
    }

    // Mặc vật phẩm từ một ô Inventory vào ô trang bị (tự chọn ô phù hợp nếu preferredSlot == null).
    public bool TryEquipFromInventory(int inventorySlotIndex, EquipmentSlotType? preferredSlot = null)
    {
        EnsureSlotsInitialized();
        ResolveInventory();
        if (playerInventory == null || !playerInventory.IsValidIndex(inventorySlotIndex))
        {
            return false;
        }

        InventorySlot invSlot = playerInventory.GetSlot(inventorySlotIndex);
        if (invSlot == null || invSlot.IsEmpty())
        {
            return false;
        }

        ItemData itemToEquip = invSlot.ItemData;
        if (itemToEquip == null || itemToEquip.EquipmentData == null)
        {
            return false;
        }

        EquipmentSlotType targetSlot;
        if (preferredSlot.HasValue)
        {
            if (!CanEquipItem(itemToEquip, preferredSlot.Value))
            {
                OnEquipmentActionFailed?.Invoke($"Không thể lắp '{itemToEquip.ItemName}' vào ô {EquipmentSlotRules.GetDisplayName(preferredSlot.Value)}!");
                return false;
            }
            targetSlot = preferredSlot.Value;
        }
        else if (!TryFindBestSlot(itemToEquip, out targetSlot))
        {
            return false;
        }

        ItemData previousEquipped = equippedItems[targetSlot];

        // Trường hợp 1: ô Inventory chỉ có 1 vật phẩm -> có thể hoán đổi thẳng với previousEquipped
        if (invSlot.Amount == 1)
        {
            playerInventory.RemoveItemFromSlot(inventorySlotIndex, 1);
            if (previousEquipped != null)
            {
                playerInventory.AddItemToSlot(inventorySlotIndex, previousEquipped, 1);
            }
        }
        else
        {
            // Trường hợp 2: stack > 1 -> kiểm tra túi còn chỗ chứa previousEquipped trước khi trừ
            if (previousEquipped != null && !playerInventory.CanAddItem(previousEquipped, 1))
            {
                OnEquipmentActionFailed?.Invoke("Túi đồ đã đầy, không thể đổi trang bị!");
                return false;
            }

            playerInventory.RemoveItemFromSlot(inventorySlotIndex, 1);
            if (previousEquipped != null)
            {
                playerInventory.TryAddItem(previousEquipped, 1);
            }
        }

        equippedItems[targetSlot] = itemToEquip;
        OnEquipmentChanged?.Invoke(targetSlot, previousEquipped, itemToEquip);
        return true;
    }

    // Tháo vật phẩm từ ô trang bị về Inventory (vào đúng ô targetInventorySlotIndex nếu được kéo thả).
    public bool TryUnequipToInventory(EquipmentSlotType slotType, int? targetInventorySlotIndex = null)
    {
        EnsureSlotsInitialized();
        ResolveInventory();
        if (playerInventory == null) return false;

        ItemData equippedItem = equippedItems[slotType];
        if (equippedItem == null) return false;

        if (targetInventorySlotIndex.HasValue && playerInventory.IsValidIndex(targetInventorySlotIndex.Value))
        {
            int targetIdx = targetInventorySlotIndex.Value;
            InventorySlot targetInvSlot = playerInventory.GetSlot(targetIdx);

            if (targetInvSlot.IsEmpty())
            {
                int rem = playerInventory.AddItemToSlot(targetIdx, equippedItem, 1);
                if (rem > 0) return false;

                equippedItems[slotType] = null;
                OnEquipmentChanged?.Invoke(slotType, equippedItem, null);
                return true;
            }

            // Nếu thả lên ô Inventory đang chứa trang bị hợp lệ cho đúng slotType -> hoán đổi luôn
            if (targetInvSlot.Amount == 1 && CanEquipItem(targetInvSlot.ItemData, slotType))
            {
                return TryEquipFromInventory(targetIdx, slotType);
            }
        }

        // Thả vào chỗ trống bất kỳ trong Inventory (từ chối nếu túi đầy để không làm mất đồ)
        if (!playerInventory.CanAddItem(equippedItem, 1))
        {
            OnEquipmentActionFailed?.Invoke("Túi đồ đã đầy, không thể tháo trang bị!");
            return false;
        }

        if (!playerInventory.TryAddItem(equippedItem, 1))
        {
            OnEquipmentActionFailed?.Invoke("Túi đồ đã đầy, không thể tháo trang bị!");
            return false;
        }

        equippedItems[slotType] = null;
        OnEquipmentChanged?.Invoke(slotType, equippedItem, null);
        return true;
    }

    // Hoán đổi trực tiếp giữa 2 ô trang bị (ví dụ Ring1 <-> Ring2) trong 1 batch thống nhất
    public bool SwapEquipmentSlots(EquipmentSlotType slotA, EquipmentSlotType slotB)
    {
        EnsureSlotsInitialized();
        if (slotA == slotB) return false;

        ItemData itemA = equippedItems[slotA];
        ItemData itemB = equippedItems[slotB];
        if (itemA == null && itemB == null) return false;

        if (itemA != null && !CanEquipItem(itemA, slotB)) return false;
        if (itemB != null && !CanEquipItem(itemB, slotA)) return false;

        equippedItems[slotA] = itemB;
        equippedItems[slotB] = itemA;

        // Phát OnEquipmentReloaded để EquipmentStatProvider cập nhật cả 2 slot trong 1 batch duy nhất (STAT-22)
        OnEquipmentReloaded?.Invoke();
        return true;
    }

    public List<EquippedSlotSaveData> CaptureSaveData()
    {
        EnsureSlotsInitialized();
        List<EquippedSlotSaveData> data = new List<EquippedSlotSaveData>();

        for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
        {
            EquipmentSlotType slot = EquipmentSlotRules.AllSlots[i];
            ItemData item = equippedItems[slot];
            if (item != null && !string.IsNullOrEmpty(item.ItemID))
            {
                data.Add(new EquippedSlotSaveData(slot, item.ItemID));
            }
        }

        return data;
    }

    public void LoadEquippedItems(IReadOnlyList<EquippedSlotSaveData> savedSlots, Func<string, ItemData> itemResolver = null)
    {
        EnsureSlotsInitialized();

        for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
        {
            equippedItems[EquipmentSlotRules.AllSlots[i]] = null;
        }

        if (savedSlots != null)
        {
            for (int i = 0; i < savedSlots.Count; i++)
            {
                EquippedSlotSaveData entry = savedSlots[i];
                if (entry == null || string.IsNullOrEmpty(entry.itemId)) continue;

                ItemData item = itemResolver != null
                    ? itemResolver(entry.itemId)
                    : (ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(entry.itemId) : null);

                if (item != null && CanEquipItem(item, entry.slotType))
                {
                    equippedItems[entry.slotType] = item;
                }
            }
        }

        OnEquipmentReloaded?.Invoke();
    }

    public void ClearAll()
    {
        EnsureSlotsInitialized();
        for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
        {
            equippedItems[EquipmentSlotRules.AllSlots[i]] = null;
        }
        OnEquipmentReloaded?.Invoke();
    }

    private void EnsureSlotsInitialized()
    {
        for (int i = 0; i < EquipmentSlotRules.AllSlots.Length; i++)
        {
            EquipmentSlotType slot = EquipmentSlotRules.AllSlots[i];
            if (!equippedItems.ContainsKey(slot))
            {
                equippedItems[slot] = null;
            }
        }
    }

    private void ResolveInventory()
    {
        if (playerInventory == null)
        {
            playerInventory = Inventory.Instance;
        }
        if (playerInventory == null)
        {
            playerInventory = FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        }
    }
}
