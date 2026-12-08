using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Phân nhóm nguồn gốc Modifier phục vụ hiển thị Tooltip giải thích chỉ số (không có Buff).
public enum StatSourceGroup
{
    Equipment = 0,
    Skill = 1,
    Permanent = 2,
    Other = 3
}

public readonly struct StatSourceContribution
{
    public readonly StatSourceGroup Group;
    public readonly string SourceId;
    public readonly StatModifierType ModifierType;
    public readonly float Value;

    public StatSourceContribution(StatSourceGroup group, string sourceId, StatModifierType modifierType, float value)
    {
        Group = group;
        SourceId = sourceId ?? string.Empty;
        ModifierType = modifierType;
        Value = value;
    }

    public static StatSourceGroup ResolveGroup(string sourceId)
    {
        if (string.IsNullOrEmpty(sourceId)) return StatSourceGroup.Other;
        if (sourceId.StartsWith("Equipment.")) return StatSourceGroup.Equipment;
        if (sourceId.StartsWith("Skill.")) return StatSourceGroup.Skill;
        if (sourceId.StartsWith("Permanent.")) return StatSourceGroup.Permanent;
        return StatSourceGroup.Other;
    }
}

// Snapshot phân rã chi tiết nguồn gốc của một chỉ số tại thời điểm truy vấn.
public class StatBreakdown
{
    public StatType StatType { get; }
    public float BaseValue { get; }
    public float FinalValue { get; }
    public float EquipmentFlat { get; }
    public float EquipmentPercentAdd { get; }
    public float SkillFlat { get; }
    public float SkillPercentAdd { get; }
    public float PermanentFlat { get; }
    public float PermanentPercentAdd { get; }
    public float OtherFlat { get; }
    public float OtherPercentAdd { get; }
    public IReadOnlyList<StatSourceContribution> Contributions { get; }

    public StatBreakdown(
        StatType statType,
        float baseValue,
        float finalValue,
        IReadOnlyList<StatSourceContribution> contributions)
    {
        StatType = statType;
        BaseValue = baseValue;
        FinalValue = finalValue;
        Contributions = contributions ?? new List<StatSourceContribution>();

        float eqFlat = 0f, eqPct = 0f;
        float skFlat = 0f, skPct = 0f;
        float pmFlat = 0f, pmPct = 0f;
        float otFlat = 0f, otPct = 0f;

        for (int i = 0; i < Contributions.Count; i++)
        {
            StatSourceContribution c = Contributions[i];
            switch (c.Group)
            {
                case StatSourceGroup.Equipment:
                    if (c.ModifierType == StatModifierType.Flat) eqFlat += c.Value;
                    else eqPct += c.Value;
                    break;
                case StatSourceGroup.Skill:
                    if (c.ModifierType == StatModifierType.Flat) skFlat += c.Value;
                    else skPct += c.Value;
                    break;
                case StatSourceGroup.Permanent:
                    if (c.ModifierType == StatModifierType.Flat) pmFlat += c.Value;
                    else pmPct += c.Value;
                    break;
                default:
                    if (c.ModifierType == StatModifierType.Flat) otFlat += c.Value;
                    else otPct += c.Value;
                    break;
            }
        }

        EquipmentFlat = eqFlat;
        EquipmentPercentAdd = eqPct;
        SkillFlat = skFlat;
        SkillPercentAdd = skPct;
        PermanentFlat = pmFlat;
        PermanentPercentAdd = pmPct;
        OtherFlat = otFlat;
        OtherPercentAdd = otPct;
    }

    public string BuildTooltipText(StatDefinition definition)
    {
        string title = definition != null && !string.IsNullOrWhiteSpace(definition.displayName)
            ? definition.displayName
            : StatType.ToString();

        StringBuilder sb = new StringBuilder();
        sb.Append($"<b>{title}</b>");

        if (definition != null && !string.IsNullOrWhiteSpace(definition.description))
        {
            sb.Append($"\n<size=82%><color=#CCCCCC>{definition.description}</color></size>");
        }

        sb.Append("\n<size=85%>");
        sb.Append($"\nChỉ số gốc: {FormatBase(definition, BaseValue)}");
        AppendGroupLine(sb, "Trang bị", EquipmentFlat, EquipmentPercentAdd, definition);
        AppendGroupLine(sb, "Kỹ năng", SkillFlat, SkillPercentAdd, definition);
        AppendGroupLine(sb, "Vĩnh viễn", PermanentFlat, PermanentPercentAdd, definition);
        if (!Mathf.Approximately(OtherFlat, 0f) || !Mathf.Approximately(OtherPercentAdd, 0f))
        {
            AppendGroupLine(sb, "Khác", OtherFlat, OtherPercentAdd, definition);
        }
        sb.Append($"\n<color=#FFD580><b>Tổng cộng: {FormatBase(definition, FinalValue)}</b></color>");
        sb.Append("</size>");

        return sb.ToString();
    }

    private static string FormatBase(StatDefinition def, float value)
    {
        return def != null ? def.FormatValue(value) : value.ToString("0.##");
    }

    private static void AppendGroupLine(StringBuilder sb, string label, float flat, float pct, StatDefinition def)
    {
        bool hasFlat = !Mathf.Approximately(flat, 0f);
        bool hasPct = !Mathf.Approximately(pct, 0f);

        if (!hasFlat && !hasPct)
        {
            sb.Append($"\n{label}: +0");
            return;
        }

        sb.Append($"\n{label}: <color=#80FF80>");
        if (hasFlat)
        {
            sb.Append(def != null
                ? def.FormatSignedDelta(flat, StatModifierType.Flat)
                : $"{(flat >= 0f ? "+" : "")}{flat:0.##}");
        }
        if (hasFlat && hasPct)
        {
            sb.Append(", ");
        }
        if (hasPct)
        {
            sb.Append($"{(pct >= 0f ? "+" : "")}{Mathf.RoundToInt(pct * 100f)}%");
        }
        sb.Append("</color>");
    }
}
