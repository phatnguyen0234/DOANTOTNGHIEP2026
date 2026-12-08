using System;
using System.Collections.Generic;
using UnityEngine;

// Đăng ký phần thưởng chỉ số vĩnh viễn theo mốc cấp độ kỹ năng vào CharacterStats (sourceId: "Skill.<SkillType>.Permanent").
// Thưởng chỉ số xuất hiện tại các mốc cấp ý nghĩa (Lv 2, 5, 8, 10) thay vì rải đều từng cấp.
[RequireComponent(typeof(CharacterStats))]
public class SkillStatProvider : MonoBehaviour
{
    [SerializeField] private CharacterStats characterStats;
    [SerializeField] private SkillProgressionSystem skillSystem;

    private void Awake()
    {
        ResolveDependencies();
    }

    private void OnEnable()
    {
        ResolveDependencies();
        SubscribeEvents();
        SyncAllSkills();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void OnDestroy()
    {
        UnsubscribeEvents();
    }

    public void SyncAllSkills()
    {
        ResolveDependencies();
        if (characterStats == null || skillSystem == null) return;

        characterStats.BeginBatchUpdate();
        try
        {
            foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
            {
                SyncSkillInternal(skill, skillSystem.GetLevel(skill));
            }
        }
        finally
        {
            characterStats.EndBatchUpdate();
        }
    }

    private void HandleSkillLevelChanged(SkillType skillType, int newLevel)
    {
        ResolveDependencies();
        if (characterStats == null) return;

        characterStats.BeginBatchUpdate();
        try
        {
            SyncSkillInternal(skillType, newLevel);
        }
        finally
        {
            characterStats.EndBatchUpdate();
        }
    }

    private void HandleSkillsReloaded()
    {
        SyncAllSkills();
    }

    private void SyncSkillInternal(SkillType skillType, int level)
    {
        string sourceId = $"Skill.{skillType}.Permanent";
        List<StatModifier> mods = BuildMilestoneModifiers(skillType, level, sourceId);

        if (mods.Count == 0)
        {
            characterStats.RemoveModifiersBySource(sourceId);
        }
        else
        {
            characterStats.ReplaceModifiersBySource(sourceId, mods);
        }
    }

    public static List<StatModifier> BuildMilestoneModifiers(SkillType skillType, int level, string sourceId)
    {
        List<StatModifier> mods = new List<StatModifier>();
        if (level < 2) return mods;

        switch (skillType)
        {
            case SkillType.Mining:
                if (level >= 2) mods.Add(new StatModifier(StatType.MiningSpeed, StatModifierType.PercentAdd, 0.05f, sourceId));
                if (level >= 5) mods.Add(new StatModifier(StatType.MiningPowerBonus, StatModifierType.Flat, 1f, sourceId));
                if (level >= 8) mods.Add(new StatModifier(StatType.MiningYieldBonus, StatModifierType.Flat, 0.10f, sourceId));
                if (level >= 10) mods.Add(new StatModifier(StatType.MiningPowerBonus, StatModifierType.Flat, 1f, sourceId));
                break;

            case SkillType.Combat:
                if (level >= 2) mods.Add(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 10f, sourceId));
                if (level >= 5) mods.Add(new StatModifier(StatType.AttackBonus, StatModifierType.Flat, 5f, sourceId));
                if (level >= 8) mods.Add(new StatModifier(StatType.CriticalChanceBonus, StatModifierType.Flat, 0.05f, sourceId));
                if (level >= 10) mods.Add(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, sourceId));
                break;

            case SkillType.Farming:
                if (level >= 2) mods.Add(new StatModifier(StatType.FarmingSpeed, StatModifierType.PercentAdd, 0.08f, sourceId));
                if (level >= 5) mods.Add(new StatModifier(StatType.HarvestBonusChance, StatModifierType.Flat, 0.05f, sourceId));
                if (level >= 8) mods.Add(new StatModifier(StatType.CropQualityBonus, StatModifierType.Flat, 0.08f, sourceId));
                if (level >= 10) mods.Add(new StatModifier(StatType.SellPriceMultiplier, StatModifierType.PercentAdd, 0.10f, sourceId));
                break;

            case SkillType.Fishing:
                if (level >= 2) mods.Add(new StatModifier(StatType.FishingControl, StatModifierType.Flat, 0.10f, sourceId));
                if (level >= 5) mods.Add(new StatModifier(StatType.FishingPowerBonus, StatModifierType.Flat, 0.10f, sourceId));
                if (level >= 8) mods.Add(new StatModifier(StatType.FishingLuckBonus, StatModifierType.Flat, 0.08f, sourceId));
                if (level >= 10) mods.Add(new StatModifier(StatType.FishingControl, StatModifierType.Flat, 0.15f, sourceId));
                break;

            case SkillType.Foraging:
                if (level >= 2) mods.Add(new StatModifier(StatType.PickupRadius, StatModifierType.Flat, 0.5f, sourceId));
                if (level >= 5) mods.Add(new StatModifier(StatType.MoveSpeed, StatModifierType.PercentAdd, 0.05f, sourceId));
                if (level >= 8) mods.Add(new StatModifier(StatType.Luck, StatModifierType.Flat, 0.03f, sourceId));
                if (level >= 10) mods.Add(new StatModifier(StatType.StaminaCostMultiplier, StatModifierType.PercentAdd, -0.10f, sourceId));
                break;
        }

        return mods;
    }

    private void ResolveDependencies()
    {
        if (characterStats == null) characterStats = GetComponent<CharacterStats>();
        if (characterStats == null) characterStats = CharacterStats.Instance;

        if (skillSystem == null) skillSystem = GetComponent<SkillProgressionSystem>();
        if (skillSystem == null) skillSystem = SkillProgressionSystem.Instance;
    }

    private void SubscribeEvents()
    {
        if (skillSystem != null)
        {
            skillSystem.OnSkillLevelChanged -= HandleSkillLevelChanged;
            skillSystem.OnSkillLevelChanged += HandleSkillLevelChanged;
            skillSystem.OnSkillsReloaded -= HandleSkillsReloaded;
            skillSystem.OnSkillsReloaded += HandleSkillsReloaded;
        }
    }

    private void UnsubscribeEvents()
    {
        if (skillSystem != null)
        {
            skillSystem.OnSkillLevelChanged -= HandleSkillLevelChanged;
            skillSystem.OnSkillsReloaded -= HandleSkillsReloaded;
        }
    }
}
