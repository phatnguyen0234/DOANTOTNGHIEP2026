using System.Collections.Generic;
using UnityEngine;

// Lớp thuần C# thực hiện công thức tính toán chỉ số cuối cùng và công thức giảm sát thương Defense.
// Tách biệt hoàn toàn khỏi MonoBehaviour để chạy Unit Test nhanh không cần tải Scene Unity.
public static class StatCalculator
{
    public const float DefaultMaxDefenseReduction = 0.75f;
    public const float DefaultDefenseScaleK = 50f;

    public static float Calculate(
        float baseValue,
        IReadOnlyList<StatModifier> modifiers,
        float minValue,
        float maxValue)
    {
        float safeMin = float.IsNaN(minValue) || float.IsInfinity(minValue) ? float.MinValue : minValue;
        float safeMax = float.IsNaN(maxValue) || float.IsInfinity(maxValue) ? float.MaxValue : maxValue;
        if (safeMax < safeMin)
        {
            safeMax = safeMin;
        }

        float safeBase = float.IsNaN(baseValue) || float.IsInfinity(baseValue) ? 0f : baseValue;

        if (modifiers == null || modifiers.Count == 0)
        {
            return Mathf.Clamp(safeBase, safeMin, safeMax);
        }

        float flat = 0f;
        float percentAdd = 0f;
        float multiplier = 1f;

        for (int i = 0; i < modifiers.Count; i++)
        {
            StatModifier modifier = modifiers[i];
            if (modifier == null || !modifier.IsValid())
            {
                continue;
            }

            switch (modifier.modifierType)
            {
                case StatModifierType.Flat:
                    flat += modifier.value;
                    break;

                case StatModifierType.PercentAdd:
                    percentAdd += modifier.value;
                    break;

                case StatModifierType.PercentMultiply:
                    multiplier *= Mathf.Max(0f, 1f + modifier.value);
                    break;
            }
        }

        float percentAddFactor = Mathf.Max(0f, 1f + percentAdd);
        float result = (safeBase + flat) * percentAddFactor * multiplier;

        if (float.IsNaN(result) || float.IsInfinity(result))
        {
            result = safeBase;
        }

        return Mathf.Clamp(result, safeMin, safeMax);
    }

    public static float CalculateForStat(
        StatType statType,
        float baseValue,
        IReadOnlyList<StatModifier> modifiers,
        float minValue,
        float maxValue)
    {
        if (modifiers == null || modifiers.Count == 0)
        {
            return Calculate(baseValue, null, minValue, maxValue);
        }

        List<StatModifier> filtered = new List<StatModifier>(modifiers.Count);
        for (int i = 0; i < modifiers.Count; i++)
        {
            StatModifier mod = modifiers[i];
            if (mod != null && mod.statType == statType && mod.IsValid())
            {
                filtered.Add(mod);
            }
        }

        return Calculate(baseValue, filtered, minValue, maxValue);
    }

    // Công thức giảm sát thương theo đường cong lợi ích giảm dần: Reduction = min(0.75, Defense / (Defense + 50))
    public static float CalculateDefenseReduction(
        float defense,
        float maxReduction = DefaultMaxDefenseReduction,
        float scaleK = DefaultDefenseScaleK)
    {
        if (float.IsNaN(defense) || float.IsInfinity(defense) || defense <= 0f)
        {
            return 0f;
        }

        float safeK = Mathf.Max(1f, scaleK);
        float safeCap = Mathf.Clamp01(maxReduction);
        float raw = defense / (defense + safeK);
        return Mathf.Clamp(raw, 0f, safeCap);
    }

    // Tính sát thương cuối cùng sau khi áp Defense; đòn hợp lệ (incomingDamage > 0) luôn gây tối thiểu 1 HP.
    public static int CalculateMitigatedDamage(
        int incomingDamage,
        float defense,
        float maxReduction = DefaultMaxDefenseReduction,
        float scaleK = DefaultDefenseScaleK)
    {
        if (incomingDamage <= 0)
        {
            return 0;
        }

        float reduction = CalculateDefenseReduction(defense, maxReduction, scaleK);
        int mitigated = Mathf.RoundToInt(incomingDamage * (1f - reduction));
        return Mathf.Max(1, mitigated);
    }
}
