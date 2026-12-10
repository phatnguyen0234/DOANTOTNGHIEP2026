using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class FishSpawnEntry
{
    [Tooltip("Dữ liệu loài cá.")]
    public FishData fishData;

    [Tooltip("Trọng số xuất hiện tại điểm câu này (càng cao càng dễ gặp).")]
    [Range(1, 100)]
    public int weight = 10;
}

// ScriptableObject định nghĩa danh sách cá có thể câu được tại một địa điểm câu cụ thể
[CreateAssetMenu(fileName = "NewFishingSpotData", menuName = "Fishing/Spot Data")]
public class FishingSpotData : ScriptableObject
{
    [Tooltip("Tên của khu vực câu cá (ví dụ: Ao Nông Trại, Sông Rừng, Bờ Biển).")]
    [SerializeField] private string spotName = "Ao Làng";

    [Tooltip("Danh sách các loài cá có thể xuất hiện tại đây.")]
    [SerializeField] private List<FishSpawnEntry> availableFishes = new List<FishSpawnEntry>();

    [Tooltip("Cá mặc định fallback nếu không chọn được cá nào.")]
    [SerializeField] private FishData fallbackFish;

    public string SpotName => spotName;
    public IReadOnlyList<FishSpawnEntry> AvailableFishes => availableFishes;

    // Bốc ngẫu nhiên 1 loài cá dựa trên tỉ lệ trọng số (Weight-based random).
    // luck (StatType.FishingLuckBonus) tăng trọng số của cá hiếm (trọng số thấp), xem FishSpawner.ApplyLuck.
    public FishData PickRandomFish(float luck = 0f, float rarityLuckScale = 2f)
    {
        if (availableFishes == null || availableFishes.Count == 0)
        {
            return fallbackFish;
        }

        int maxWeight = 0;
        for (int i = 0; i < availableFishes.Count; i++)
        {
            if (availableFishes[i] != null && availableFishes[i].fishData != null)
            {
                maxWeight = Mathf.Max(maxWeight, Mathf.Max(1, availableFishes[i].weight));
            }
        }

        if (maxWeight <= 0) return fallbackFish;

        float totalWeight = 0f;
        for (int i = 0; i < availableFishes.Count; i++)
        {
            FishSpawnEntry entry = availableFishes[i];
            if (entry == null || entry.fishData == null) continue;
            totalWeight += FishSpawner.ApplyLuck(entry.weight, maxWeight, luck, rarityLuckScale);
        }

        float randomVal = UnityEngine.Random.Range(0f, totalWeight);
        float currentSum = 0f;

        for (int i = 0; i < availableFishes.Count; i++)
        {
            FishSpawnEntry entry = availableFishes[i];
            if (entry == null || entry.fishData == null) continue;

            currentSum += FishSpawner.ApplyLuck(entry.weight, maxWeight, luck, rarityLuckScale);
            if (randomVal < currentSum)
            {
                return entry.fishData;
            }
        }

        return fallbackFish ?? availableFishes[0].fishData;
    }
}
