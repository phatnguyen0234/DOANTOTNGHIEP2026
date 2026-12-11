using System;
using UnityEngine;

// Định nghĩa quy tắc hiển thị và giới hạn hợp lệ cho một loại chỉ số.
[Serializable]
public class StatDefinition
{
    public StatType statType;
    public string displayName;
    [TextArea(1, 3)]
    public string description;

    public float defaultValue;
    public float minValue;
    public float maxValue;

    public bool displayAsPercentage;
    [Range(0, 2)]
    public int decimalPlaces = 0;

    public StatDefinition() { }

    public StatDefinition(
        StatType statType,
        string displayName,
        string description,
        float defaultValue,
        float minValue,
        float maxValue,
        bool displayAsPercentage = false,
        int decimalPlaces = 0)
    {
        this.statType = statType;
        this.displayName = displayName;
        this.description = description;
        this.defaultValue = defaultValue;
        this.minValue = minValue;
        this.maxValue = maxValue;
        this.displayAsPercentage = displayAsPercentage;
        this.decimalPlaces = Mathf.Clamp(decimalPlaces, 0, 2);
    }

    public string FormatValue(float value)
    {
        if (displayAsPercentage)
        {
            float percent = value * 100f;
            return decimalPlaces > 0
                ? $"{percent.ToString($"F{decimalPlaces}")}%"
                : $"{Mathf.RoundToInt(percent)}%";
        }

        return decimalPlaces > 0
            ? value.ToString($"F{decimalPlaces}")
            : Mathf.RoundToInt(value).ToString();
    }

    public string FormatSignedDelta(float value, StatModifierType modifierType)
    {
        string sign = value >= 0f ? "+" : "";
        if (modifierType == StatModifierType.PercentAdd)
        {
            return $"{sign}{Mathf.RoundToInt(value * 100f)}%";
        }

        if (modifierType == StatModifierType.PercentMultiply)
        {
            float factor = Mathf.Max(0f, 1f + value);
            return $"x{factor:0.##}";
        }

        if (displayAsPercentage)
        {
            float percent = value * 100f;
            return decimalPlaces > 0
                ? $"{sign}{percent.ToString($"F{decimalPlaces}")}%"
                : $"{sign}{Mathf.RoundToInt(percent)}%";
        }

        return decimalPlaces > 0
            ? $"{sign}{value.ToString($"F{decimalPlaces}")}"
            : $"{sign}{Mathf.RoundToInt(value)}";
    }
}
