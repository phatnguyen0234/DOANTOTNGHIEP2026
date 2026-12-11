using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct BaseStatEntry
{
    public StatType statType;
    public float value;

    public BaseStatEntry(StatType statType, float value)
    {
        this.statType = statType;
        this.value = value;
    }
}

// ScriptableObject chứa bộ chỉ số gốc mặc định của nhân vật.
// TUYỆT ĐỐI KHÔNG ghi đè asset này trong runtime.
[CreateAssetMenu(fileName = "PlayerBaseStats", menuName = "Character/Base Stats")]
public class CharacterBaseStatsData : ScriptableObject
{
    [SerializeField] private List<BaseStatEntry> baseStats = new List<BaseStatEntry>();

    public IReadOnlyList<BaseStatEntry> BaseStats => baseStats;

    public bool TryGetBaseValue(StatType statType, out float value)
    {
        if (baseStats != null)
        {
            for (int i = 0; i < baseStats.Count; i++)
            {
                if (baseStats[i].statType == statType)
                {
                    value = baseStats[i].value;
                    return true;
                }
            }
        }

        value = 0f;
        return false;
    }

    public void SetBaseStats(List<BaseStatEntry> entries)
    {
        baseStats = entries ?? new List<BaseStatEntry>();
    }

    // Bộ chỉ số gốc mặc định khớp chính xác với giá trị hiện tại trong Main.unity
    public static List<BaseStatEntry> CreateDefaultPlayerEntries()
    {
        return new List<BaseStatEntry>
        {
            // Giai đoạn 1 - Chỉ số lõi
            new BaseStatEntry(StatType.MaxHealth, 100f),
            new BaseStatEntry(StatType.MaxStamina, 270f),
            new BaseStatEntry(StatType.MoveSpeed, 8f),
            new BaseStatEntry(StatType.AttackBonus, 0f),
            new BaseStatEntry(StatType.DamageMultiplier, 1f),
            new BaseStatEntry(StatType.Defense, 0f),
            new BaseStatEntry(StatType.AttackSpeed, 1f),
            new BaseStatEntry(StatType.CriticalChanceBonus, 0f),
            new BaseStatEntry(StatType.CriticalDamageBonus, 0f),
            new BaseStatEntry(StatType.MiningPowerBonus, 0f),
            new BaseStatEntry(StatType.MiningSpeed, 1f),
            new BaseStatEntry(StatType.Luck, 0f),

            // Giai đoạn 2 - Chỉ số mở rộng
            new BaseStatEntry(StatType.HealingMultiplier, 1f),
            new BaseStatEntry(StatType.StaminaCostMultiplier, 1f),
            new BaseStatEntry(StatType.KnockbackResistance, 0f),
            new BaseStatEntry(StatType.MiningYieldBonus, 0f),
            new BaseStatEntry(StatType.PickupRadius, 2f),
            new BaseStatEntry(StatType.FarmingSpeed, 1f),
            new BaseStatEntry(StatType.HarvestBonusChance, 0f),
            new BaseStatEntry(StatType.CropQualityBonus, 0f),
            new BaseStatEntry(StatType.FishingPowerBonus, 0f),
            new BaseStatEntry(StatType.FishingLuckBonus, 0f),
            new BaseStatEntry(StatType.FishingControl, 0f),
            new BaseStatEntry(StatType.SellPriceMultiplier, 1f)
        };
    }
}
