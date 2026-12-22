
using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class FoodEffectProvider
{
    private const string Source = "Food.Temporary";
    // Preserve room for the existing float calculator to multiply contributions before it applies stat caps.
    private const double MaxContribution = 1e12;

    private readonly Dictionary<string, ActiveFood> active = new Dictionary<string, ActiveFood>(StringComparer.Ordinal);
    private readonly List<string> expired = new List<string>();
    private readonly List<StatModifier> modifiers = new List<StatModifier>();
    private CharacterStats stats;

    private struct ActiveFood
    {
        public FoodEffectEntry entry;
        public double endsAt;
    }

    public void Bind(CharacterStats target)
    {
        if (stats == target) return;
        if (stats != null) stats.RemoveModifiersBySource(Source);
        stats = target;
        Rebuild();
    }

    public void Apply(FoodEffectEntry entry, double now)
    {
        Expire(now);
        if (!entry.HasTimed) return;
        active[entry.Item.ItemID] = new ActiveFood { entry = entry, endsAt = now + entry.durationSeconds };
        Rebuild();
    }

    public void Expire(double now)
    {
        expired.Clear();
        foreach (var pair in active)
            if (pair.Value.endsAt <= now) expired.Add(pair.Key);
        if (expired.Count == 0) return;

        foreach (string id in expired) active.Remove(id);
        Rebuild();
    }

    public bool HasActive => active.Count > 0;

    public void Clear()
    {
        if (!HasActive) return;
        active.Clear();
        if (stats != null) stats.RemoveModifiersBySource(Source);
    }

    internal static int GetFarmMiningDamage(int configuredDamage, CharacterStats stats)
    {
        if (stats == null) return configuredDamage;

        const StatType type = StatType.MiningPowerBonus;
        var otherModifiers = new List<StatModifier>();
        bool hasFoodBonus = false;
        foreach (StatModifier modifier in stats.GetModifiers(type))
        {
            if (modifier.sourceId == Source) hasFoodBonus = true;
            else otherModifiers.Add(modifier);
        }
        if (!hasFoodBonus) return configuredDamage;

        StatDefinition definition = stats.GetDefinition(type);
        float baseline = StatCalculator.Calculate(stats.GetBaseValue(type), otherModifiers,
            definition.minValue, definition.maxValue);
        int bonus = Mathf.FloorToInt(stats.GetValue(type)) - Mathf.FloorToInt(baseline);
        return configuredDamage + Mathf.Max(0, bonus);
    }

    private void Rebuild()
    {
        if (stats == null) return;

        double health = 0, stamina = 0, attack = 0, defense = 0, mining = 0, radius = 0;
        double moveSpeed = 0, attackSpeed = 0, miningSpeed = 0, crit = 0, resist = 0, cost = 0;
        foreach (var food in active.Values)
        {
            FoodFlatEffects flat = food.entry.flat;
            health += flat.maxHealth;
            stamina += flat.maxStamina;
            attack += flat.attack;
            defense += flat.defense;
            mining += flat.miningPower;
            radius += flat.pickupRadius;

            FoodPercentEffects percent = food.entry.percent;
            moveSpeed += percent.moveSpeed;
            attackSpeed += percent.attackSpeed;
            miningSpeed += percent.miningSpeed;
            crit += percent.critChance;
            resist += percent.knockbackResistance;
            cost += percent.staminaCostReduction;
        }

        modifiers.Clear();
        Add(StatType.MaxHealth, health);
        Add(StatType.MaxStamina, stamina);
        Add(StatType.AttackBonus, attack);
        Add(StatType.Defense, defense);
        Add(StatType.MiningPowerBonus, mining);
        Add(StatType.PickupRadius, radius);
        Add(StatType.MoveSpeed, moveSpeed / 100d, StatModifierType.PercentMultiply);
        Add(StatType.AttackSpeed, attackSpeed / 100d, StatModifierType.PercentMultiply);
        Add(StatType.MiningSpeed, miningSpeed / 100d, StatModifierType.PercentMultiply);
        Add(StatType.CriticalChanceBonus, crit / 100d);
        Add(StatType.KnockbackResistance, resist / 100d);
        Add(StatType.StaminaCostMultiplier, -Math.Min(1d, cost / 100d), StatModifierType.PercentMultiply);
        stats.ReplaceModifiersBySource(Source, modifiers);
    }

    private void Add(StatType stat, double value, StatModifierType type = StatModifierType.Flat)
    {
        if (value != 0d) modifiers.Add(new StatModifier(stat, type, (float)Math.Min(value, MaxContribution), Source));
    }
}
