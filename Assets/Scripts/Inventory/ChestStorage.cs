using System;
using System.Collections.Generic;
using UnityEngine;

// Dữ liệu save của một rương: mã định danh + nội dung các ô (dùng lại InventoryData/InventorySlotData).
[Serializable]
public class ChestSaveData
{
    public string chestId;
    public InventoryData inventory;

    public ChestSaveData(string chestId, InventoryData inventory)
    {
        this.chestId = chestId;
        this.inventory = inventory;
    }
}

// Kho lưu nội dung mọi rương trong suốt phiên chơi (tĩnh, sống qua các lần đổi scene).
// - Rương ghi ảnh chụp vào đây mỗi khi Inventory của nó thay đổi, nên khi Main.unity bị nạp lại
//   (đi vào nhà, xuống mỏ) nội dung rương không bị mất.
// - Rương mới sinh ra trong scene tự nạp lại nội dung từ đây ở Start().
// - SaveManager chuyển dữ liệu giữa kho này và save.json (chỉ nạp từ file ở lần Load đầu tiên của phiên).
public static class ChestStorage
{
    // Ảnh chụp nội dung một rương, giữ thẳng tham chiếu ItemData để không phụ thuộc ItemDatabase khi còn trong phiên
    private class ChestSnapshot
    {
        public int capacity;
        public readonly List<SlotEntry> slots = new List<SlotEntry>();
    }

    private struct SlotEntry
    {
        public int slotIndex;
        public ItemData item;
        public int amount;
    }

    private static readonly Dictionary<string, ChestSnapshot> snapshots = new Dictionary<string, ChestSnapshot>();
    private static readonly Dictionary<string, Chest> liveChests = new Dictionary<string, Chest>();
    private static bool loadedFromSave;

    // Reset khi vào Play Mode (hỗ trợ tắt Domain Reload)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        snapshots.Clear();
        liveChests.Clear();
        loadedFromSave = false;
    }

    // Đăng ký rương đang tồn tại trong scene; cảnh báo nếu trùng ID (2 rương sẽ ghi đè dữ liệu của nhau)
    public static void Register(Chest chest)
    {
        if (chest == null || string.IsNullOrEmpty(chest.ChestId)) return;

        if (liveChests.TryGetValue(chest.ChestId, out Chest other) && other != null && other != chest)
        {
            Debug.LogWarning($"[ChestStorage] Trùng chestId '{chest.ChestId}' giữa '{other.name}' và '{chest.name}'. Hãy đặt chestId riêng trong Inspector.", chest);
        }

        liveChests[chest.ChestId] = chest;
    }

    public static void Unregister(Chest chest)
    {
        if (chest == null || string.IsNullOrEmpty(chest.ChestId)) return;

        if (liveChests.TryGetValue(chest.ChestId, out Chest current) && current == chest)
        {
            liveChests.Remove(chest.ChestId);
        }
    }

    // Chụp lại nội dung hiện tại của rương vào kho
    public static void Store(Chest chest)
    {
        if (chest == null || string.IsNullOrEmpty(chest.ChestId) || chest.Inventory == null) return;

        Inventory inventory = chest.Inventory;
        ChestSnapshot snapshot = new ChestSnapshot { capacity = inventory.Capacity };

        for (int i = 0; i < inventory.Capacity; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);
            if (slot == null || slot.IsEmpty()) continue;

            snapshot.slots.Add(new SlotEntry { slotIndex = i, item = slot.ItemData, amount = slot.Amount });
        }

        snapshots[chest.ChestId] = snapshot;
    }

    // Nạp lại nội dung đã lưu vào rương. Trả về false nếu rương chưa có dữ liệu (giữ nguyên nội dung mặc định).
    public static bool TryRestore(Chest chest)
    {
        if (chest == null || string.IsNullOrEmpty(chest.ChestId) || chest.Inventory == null) return false;
        if (!snapshots.TryGetValue(chest.ChestId, out ChestSnapshot snapshot)) return false;

        Inventory inventory = chest.Inventory;
        inventory.ClearAll();

        foreach (SlotEntry entry in snapshot.slots)
        {
            if (entry.item == null || entry.amount <= 0) continue;

            if (inventory.IsValidIndex(entry.slotIndex))
            {
                int leftover = inventory.AddItemToSlot(entry.slotIndex, entry.item, entry.amount);
                if (leftover > 0) inventory.AddItem(entry.item, leftover);
            }
            else
            {
                // Sức chứa rương bị giảm so với lúc lưu: dồn vào ô trống còn lại
                inventory.AddItem(entry.item, entry.amount);
            }
        }

        return true;
    }

    // Xuất toàn bộ kho ra dạng save (chụp lại các rương đang sống trước để có dữ liệu mới nhất)
    public static List<ChestSaveData> CaptureAll()
    {
        foreach (Chest chest in liveChests.Values)
        {
            if (chest != null) Store(chest);
        }

        List<ChestSaveData> result = new List<ChestSaveData>(snapshots.Count);
        foreach (KeyValuePair<string, ChestSnapshot> pair in snapshots)
        {
            List<InventorySlotData> slotData = new List<InventorySlotData>(pair.Value.slots.Count);
            foreach (SlotEntry entry in pair.Value.slots)
            {
                if (entry.item == null) continue;
                slotData.Add(new InventorySlotData(entry.slotIndex, entry.item.ItemID, entry.amount));
            }

            result.Add(new ChestSaveData(pair.Key, new InventoryData(pair.Value.capacity, slotData)));
        }

        return result;
    }

    // Nạp dữ liệu rương từ save.json vào kho. Chỉ thực hiện ở lần Load đầu tiên của phiên:
    // các lần nạp lại Main sau đó, dữ liệu trong bộ nhớ mới là bản mới nhất.
    public static void LoadFromSave(List<ChestSaveData> data)
    {
        if (loadedFromSave) return;
        loadedFromSave = true;

        if (data == null) return;

        foreach (ChestSaveData chestData in data)
        {
            if (chestData == null || string.IsNullOrEmpty(chestData.chestId)) continue;

            ChestSnapshot snapshot = new ChestSnapshot
            {
                capacity = chestData.inventory != null ? chestData.inventory.capacity : 0
            };

            if (chestData.inventory != null && chestData.inventory.slots != null)
            {
                foreach (InventorySlotData slotData in chestData.inventory.slots)
                {
                    if (slotData == null || string.IsNullOrEmpty(slotData.itemId)) continue;

                    ItemData item = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(slotData.itemId) : null;
                    if (item == null)
                    {
                        Debug.LogWarning($"[ChestStorage] Không tìm thấy ItemData '{slotData.itemId}' trong ItemDatabase khi nạp rương '{chestData.chestId}'.");
                        continue;
                    }

                    snapshot.slots.Add(new SlotEntry { slotIndex = slotData.slotIndex, item = item, amount = slotData.amount });
                }
            }

            snapshots[chestData.chestId] = snapshot;
        }
    }
}
