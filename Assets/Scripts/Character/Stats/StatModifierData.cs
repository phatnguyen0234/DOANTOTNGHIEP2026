using System;

// Dữ liệu tĩnh khai báo một Modifier trong ScriptableObject (vd: EquipmentData).
// Không chứa sourceId vì sourceId được gán động theo vị trí/nguồn tại runtime.
[Serializable]
public class StatModifierData
{
    public StatType statType;
    public StatModifierType modifierType = StatModifierType.Flat;
    public float value;

    public StatModifierData() { }

    public StatModifierData(StatType statType, StatModifierType modifierType, float value)
    {
        this.statType = statType;
        this.modifierType = modifierType;
        this.value = value;
    }

    public bool IsValid()
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    public StatModifier ToRuntimeModifier(string sourceId)
    {
        return new StatModifier(statType, modifierType, value, sourceId);
    }
}
