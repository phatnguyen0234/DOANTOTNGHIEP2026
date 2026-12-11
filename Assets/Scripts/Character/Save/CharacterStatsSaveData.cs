using System;
using System.Collections.Generic;

// Hợp đồng dữ liệu SaveGame cho Character Stats System (phiên bản 1, tương thích JsonUtility).
// KHÔNG lưu Final Stats hay Modifier sinh từ trang bị — toàn bộ chỉ số cuối được tái tạo khi Load.
[Serializable]
public class CharacterStatsSaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public int currentHealth = 100;
    public float currentStamina = 270f;
    public List<PermanentStatBonusSaveData> permanentBonuses = new List<PermanentStatBonusSaveData>();
    public List<EquippedSlotSaveData> equippedSlots = new List<EquippedSlotSaveData>();
    public List<SkillProgressSaveData> skillProgress = new List<SkillProgressSaveData>();
}

[Serializable]
public class PermanentStatBonusSaveData
{
    public StatType statType;
    public StatModifierType modifierType;
    public float value;
    public string sourceId;

    public PermanentStatBonusSaveData() { }

    public PermanentStatBonusSaveData(StatType statType, StatModifierType modifierType, float value, string sourceId)
    {
        this.statType = statType;
        this.modifierType = modifierType;
        this.value = value;
        this.sourceId = sourceId ?? string.Empty;
    }
}

[Serializable]
public class EquippedSlotSaveData
{
    public EquipmentSlotType slotType;
    public string itemId;

    public EquippedSlotSaveData() { }

    public EquippedSlotSaveData(EquipmentSlotType slotType, string itemId)
    {
        this.slotType = slotType;
        this.itemId = itemId ?? string.Empty;
    }
}

[Serializable]
public class SkillProgressSaveData
{
    public int skillType;
    public int level;
    public int currentExp;

    public SkillProgressSaveData() { }

    public SkillProgressSaveData(int skillType, int level, int currentExp)
    {
        this.skillType = skillType;
        this.level = level;
        this.currentExp = currentExp;
    }
}
