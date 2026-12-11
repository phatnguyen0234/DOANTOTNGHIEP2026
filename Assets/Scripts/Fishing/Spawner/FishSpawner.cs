using System.Collections.Generic;
using UnityEngine;

// Thành phần lựa chọn loài cá xuất hiện trong lượt câu dựa theo địa điểm và độ hiếm
public class FishSpawner : MonoBehaviour
{
    [Header("Default Fish Pool")]
    [Tooltip("Danh sách các loài cá mặc định của thế giới nếu không ở trong Spot đặc biệt.")]
    [SerializeField] private List<FishData> defaultFishPool = new List<FishData>();

    [Tooltip("Cá mặc định nếu danh sách rỗng.")]
    [SerializeField] private FishData fallbackFish;

    [Header("Fishing Luck")]
    [Tooltip("Mức tăng trọng số tối đa cho cá hiếm nhất ứng với mỗi 1.0 FishingLuckBonus (luck 0.5 & hệ số 2 -> cá hiếm nhất x2 trọng số).")]
    [SerializeField, Min(0f)] private float rarityLuckScale = 2f;

    // Chọn ra 1 loài cá cho lượt câu hiện tại (có tính chỉ số FishingLuckBonus của người chơi)
    public FishData SpawnFish(FishingSpotData spotData, FishingRodData rodData)
    {
        float luck = CharacterStats.Instance != null ? Mathf.Max(0f, CharacterStats.Instance.GetValue(StatType.FishingLuckBonus)) : 0f;

        // 1. Ưu tiên lấy từ dữ liệu điểm câu (FishingSpotData) nếu có
        if (spotData != null)
        {
            FishData picked = spotData.PickRandomFish(luck, rarityLuckScale);
            if (picked != null) return picked;
        }

        // 2. Chọn từ bảng cá mặc định
        if (defaultFishPool != null && defaultFishPool.Count > 0)
        {
            int maxWeight = 0;
            for (int i = 0; i < defaultFishPool.Count; i++)
            {
                if (defaultFishPool[i] != null)
                {
                    maxWeight = Mathf.Max(maxWeight, Mathf.Max(1, defaultFishPool[i].SpawnWeight));
                }
            }

            if (maxWeight > 0)
            {
                float totalWeight = 0f;
                for (int i = 0; i < defaultFishPool.Count; i++)
                {
                    if (defaultFishPool[i] != null)
                    {
                        totalWeight += ApplyLuck(defaultFishPool[i].SpawnWeight, maxWeight, luck, rarityLuckScale);
                    }
                }

                float randomVal = Random.Range(0f, totalWeight);
                float currentSum = 0f;

                for (int i = 0; i < defaultFishPool.Count; i++)
                {
                    FishData fish = defaultFishPool[i];
                    if (fish == null) continue;

                    currentSum += ApplyLuck(fish.SpawnWeight, maxWeight, luck, rarityLuckScale);
                    if (randomVal < currentSum)
                    {
                        return fish;
                    }
                }
            }

            return defaultFishPool[0];
        }

        return fallbackFish;
    }

    // Trọng số sau khi tính may mắn: cá càng hiếm (trọng số càng thấp so với cá phổ biến nhất) càng được cộng nhiều.
    // weight' = weight * (1 + luck * (1 - weight / maxWeight) * rarityScale); cá phổ biến nhất giữ nguyên.
    public static float ApplyLuck(int weight, int maxWeight, float luck, float rarityScale)
    {
        float w = Mathf.Max(1, weight);
        if (luck <= 0f || maxWeight <= 0) return w;

        float rarity = 1f - Mathf.Clamp01(w / maxWeight);
        return w * (1f + luck * rarity * rarityScale);
    }
}
