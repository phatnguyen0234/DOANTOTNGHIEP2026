using UnityEngine;

public static class QualityCalculator
{
    public static CropQuality DetermineQuality(FertilizerType fertilizer)
    {
        float qualityBonus = CharacterStats.Instance != null
            ? Mathf.Clamp(CharacterStats.Instance.GetValue(StatType.CropQualityBonus), 0f, 0.5f)
            : 0f;
        return DetermineQuality(fertilizer, qualityBonus);
    }

    public static CropQuality DetermineQuality(FertilizerType fertilizer, float cropQualityBonus)
    {
        float bonus = Mathf.Clamp(cropQualityBonus, 0f, 0.5f);
        float roll = Mathf.Clamp01(Random.value - bonus * 0.5f);
        switch (fertilizer)
        {
            case FertilizerType.DeluxeFertilizer:
                if (roll < 0.15f + bonus * 0.3f) return CropQuality.Iridium;
                else if (roll < 0.6f) return CropQuality.Gold;
                else return CropQuality.Silver;
            case FertilizerType.QualityFertilizer:
                if (roll < Mathf.Max(0.05f, 0.2f - bonus * 0.4f)) return CropQuality.Normal;
                else if (roll < 0.65f) return CropQuality.Silver;
                else return CropQuality.Gold;
            case FertilizerType.BasicFertilizer:
                if (roll < 0.2f + bonus * 0.3f) return CropQuality.Gold;
                else if (roll < 0.6f) return CropQuality.Silver;
                else return CropQuality.Normal;
            case FertilizerType.None:
            default:
                if (roll < 0.1f + bonus * 0.3f) return CropQuality.Gold;
                else if (roll < 0.4f + bonus * 0.2f) return CropQuality.Silver;
                else return CropQuality.Normal;
        }
    }

    public static float GetPrice(CropQuality quality) 
    {
        switch (quality)
        {
            case CropQuality.Silver:
                return 1.25f;
            case CropQuality.Gold:
                return 1.5f;
            case CropQuality.Iridium:
                return 2f;
            default:
                return 1f;
        }
    }
}
