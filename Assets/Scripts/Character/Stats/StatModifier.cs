using System;

// Đại diện cho một nguồn thay đổi chỉ số đang hoạt động tại runtime.
// sourceId xác định nguồn gốc (vd: "Equipment.Ring1", "Skill.Mining.Permanent", "Permanent.Elixir") để thêm/xóa chính xác.
[Serializable]
public class StatModifier
{
    public StatType statType;
    public StatModifierType modifierType;
    public float value;
    public string sourceId;

    public StatModifier() { }

    public StatModifier(StatType statType, StatModifierType modifierType, float value, string sourceId)
    {
        this.statType = statType;
        this.modifierType = modifierType;
        this.value = value;
        this.sourceId = sourceId ?? string.Empty;
    }

    public bool IsValid()
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
