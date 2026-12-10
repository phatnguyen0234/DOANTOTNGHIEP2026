using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Bảng phần thưởng rương ở các tầng an toàn (RewardChamber: 5, 15, ..., 115), dùng chung cho Phase 7 (tầng 5) và Phase 8.
// Phần thưởng tăng dần theo độ sâu và bám theo quặng của từng khu: Earth (đồng/sắt), Ice (vàng/băng/bạch kim), Lava (đỏ thẫm/hắc diện/bóng tối).
// Muốn đổi phần thưởng: sửa bảng này rồi chạy lại Phase 7 và Phase 8 (đừng sửa tay MineFloor_xx.asset, lần build sau sẽ ghi đè).
public static class MineRewardTable
{
    private const string ResourceItemFolder = "Assets/Data/InventoryItem/Resource";

    private static readonly Dictionary<int, (string item, int amount)[]> RewardsByFloor = new Dictionary<int, (string, int)[]>
    {
        // ---- Earth (1–40) ----
        { 5,   new[] { ("Copper Bar", 5), ("Coal", 5), ("Small Health Potion", 2) } },
        { 15,  new[] { ("Copper Bar", 8), ("Iron Ore", 5), ("Small Health Potion", 3) } },
        { 25,  new[] { ("Iron Bar", 5), ("Coal", 10), ("Topaz", 1), ("Medium Health Potion", 2) } },
        { 35,  new[] { ("Iron Bar", 8), ("Gold Ore", 5), ("Amethyst", 1), ("Medium Health Potion", 2) } },

        // ---- Ice (41–80) ----
        { 45,  new[] { ("Gold Bar", 3), ("Frost Ore", 5), ("Medium Health Potion", 3) } },
        { 55,  new[] { ("Gold Bar", 5), ("Frost Bar", 3), ("Sapphire", 1), ("Stamina Potion", 2) } },
        { 65,  new[] { ("Frost Bar", 5), ("Platinum Ore", 5), ("Amethyst", 2), ("Medium Health Potion", 3) } },
        { 75,  new[] { ("Platinum Bar", 3), ("Frost Bar", 5), ("Diamond", 1), ("Large Health Potion", 2) } },

        // ---- Lava (81–120) ----
        { 85,  new[] { ("Platinum Bar", 5), ("Crimson Ore", 5), ("Ruby", 1), ("Large Health Potion", 2) } },
        { 95,  new[] { ("Crimson Bar", 5), ("Obsidian Ore", 5), ("Emerald", 1), ("Large Health Potion", 3) } },
        { 105, new[] { ("Obsidian Bar", 5), ("Shadow Ore", 5), ("Pink Sapphire", 1), ("Stamina Potion", 2), ("Large Health Potion", 3) } },
        { 115, new[] { ("Shadow Bar", 5), ("Obsidian Bar", 5), ("Diamond", 2), ("Large Health Potion", 3) } },
    };

    public static bool HasRewards(int floorNumber)
    {
        return RewardsByFloor.ContainsKey(floorNumber);
    }

    // Trả về danh sách phần thưởng của tầng (rỗng nếu tầng không có trong bảng). Bỏ qua và cảnh báo vật phẩm không tìm thấy.
    public static List<MineRewardEntry> Build(int floorNumber)
    {
        List<MineRewardEntry> result = new List<MineRewardEntry>();
        if (!RewardsByFloor.TryGetValue(floorNumber, out (string item, int amount)[] entries)) return result;

        foreach ((string itemName, int amount) in entries)
        {
            string path = $"{ResourceItemFolder}/{itemName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                Debug.LogWarning($"[MineRewardTable] Tầng {floorNumber}: không tìm thấy vật phẩm '{path}', bỏ qua.");
                continue;
            }

            result.Add(new MineRewardEntry { item = item, amount = Mathf.Max(1, amount) });
        }

        return result;
    }

    // Ghi danh sách phần thưởng vào SerializedProperty "fixedRewards" của MineFloorData
    public static void Write(SerializedProperty rewardsProp, List<MineRewardEntry> rewards)
    {
        rewardsProp.ClearArray();
        if (rewards == null) return;

        for (int i = 0; i < rewards.Count; i++)
        {
            rewardsProp.InsertArrayElementAtIndex(i);
            SerializedProperty elem = rewardsProp.GetArrayElementAtIndex(i);
            elem.FindPropertyRelative("item").objectReferenceValue = rewards[i].item;
            elem.FindPropertyRelative("amount").intValue = Mathf.Max(1, rewards[i].amount);
        }
    }
}
