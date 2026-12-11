using System.Collections.Generic;
using System.Text;
using UnityEngine;

// ScriptableObject cấu hình trang bị tĩnh (liên kết 2 chiều với ItemData tương tự WeaponData / MiningToolData).
// Chỉ chứa định nghĩa StatModifierData; sourceId được tạo tại runtime dựa theo EquipmentSlotType (vd: "Equipment.Ring1").
[CreateAssetMenu(fileName = "EquipmentData_New", menuName = "Character/Equipment Data")]
public class EquipmentData : ScriptableObject
{
    [Header("Link & Classification")]
    [SerializeField] private ItemData itemData;
    [SerializeField] private EquipmentCategory category = EquipmentCategory.Ring;

    [Header("Stat Modifiers")]
    [SerializeField] private List<StatModifierData> modifiers = new List<StatModifierData>();

    public ItemData ItemData => itemData;
    public EquipmentCategory Category => category;
    public IReadOnlyList<StatModifierData> Modifiers => modifiers;

    public void Configure(ItemData linkedItem, EquipmentCategory equipmentCategory, List<StatModifierData> statModifiers)
    {
        itemData = linkedItem;
        category = equipmentCategory;
        modifiers = statModifiers ?? new List<StatModifierData>();
    }

    public List<StatModifier> BuildRuntimeModifiers(string sourceId)
    {
        List<StatModifier> runtimeMods = new List<StatModifier>(modifiers != null ? modifiers.Count : 0);
        if (modifiers == null) return runtimeMods;

        for (int i = 0; i < modifiers.Count; i++)
        {
            StatModifierData data = modifiers[i];
            if (data != null && data.IsValid())
            {
                runtimeMods.Add(data.ToRuntimeModifier(sourceId));
            }
        }

        return runtimeMods;
    }

    public string BuildTooltipStatsLine(StatDatabase database = null)
    {
        if (modifiers == null || modifiers.Count == 0)
        {
            return string.Empty;
        }

        StatDatabase db = database != null ? database : (CharacterStats.Instance != null ? CharacterStats.Instance.Database : null);
        StringBuilder sb = new StringBuilder();

        for (int i = 0; i < modifiers.Count; i++)
        {
            StatModifierData mod = modifiers[i];
            if (mod == null || !mod.IsValid()) continue;

            if (sb.Length > 0) sb.Append("\n");

            StatDefinition def = db != null ? db.GetDefinition(mod.statType) : null;
            string statLabel = def != null && !string.IsNullOrWhiteSpace(def.displayName)
                ? def.displayName
                : mod.statType.ToString();

            string formattedValue = def != null
                ? def.FormatSignedDelta(mod.value, mod.modifierType)
                : FormatFallback(mod);

            sb.Append($"{formattedValue} {statLabel}");
        }

        return sb.ToString();
    }

    private static string FormatFallback(StatModifierData mod)
    {
        string sign = mod.value >= 0f ? "+" : "";
        return mod.modifierType switch
        {
            StatModifierType.PercentAdd => $"{sign}{Mathf.RoundToInt(mod.value * 100f)}%",
            StatModifierType.PercentMultiply => $"x{Mathf.Max(0f, 1f + mod.value):0.##}",
            _ => $"{sign}{mod.value:0.##}"
        };
    }
}
