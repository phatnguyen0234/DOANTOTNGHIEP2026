
using System;
using UnityEngine;

public sealed class FoodEffectDatabase : ScriptableObject
{
    [Tooltip("One entry per food. All-zero entries preserve the item's existing behavior.")]
    [SerializeField] private FoodEffectEntry[] foods = Array.Empty<FoodEffectEntry>();

    public static bool IsFood(ItemData item) => item != null && item.ItemType == ItemType.Food;

    public FoodEffectEntry Find(ItemData item)
    {
        if (!IsFood(item)) return null;

        foreach (FoodEffectEntry entry in foods)
        {
            if (entry != null && entry.Item == item && entry.IsConfigured && entry.IsValid)
                return entry;
        }
        return null;
    }

#if UNITY_EDITOR
    public void SetImportedEntries(FoodEffectEntry[] entries) => foods = entries;
#endif
}

[Serializable]
public sealed class FoodEffectEntry
{
    [Tooltip("Exact inventory asset. Its case-sensitive ItemID is the JSON itemId.")]
    [SerializeField] private ItemData item;
    [Tooltip("Scaled gameplay seconds. Positive for any temporary modifier. Zero allows an instant-only or unconfigured entry.")]
    [Min(0)] public float durationSeconds;

    [Header("Instant Restore (Points Once)")]
    public FoodInstantEffects instant;
    [Header("Temporary Flat Bonuses")]
    public FoodFlatEffects flat;
    [Header("Temporary Percent Bonuses")]
    public FoodPercentEffects percent;

    public FoodEffectEntry(ItemData item) => this.item = item;

    public ItemData Item => item;
    public bool HasTimed => flat.HasValues || percent.HasValues;
    public bool IsConfigured => instant.health > 0f || instant.stamina > 0f || HasTimed;

    public bool IsValid => IsMagnitude(durationSeconds) && IsMagnitude(instant.health) && IsMagnitude(instant.stamina) &&
        flat.IsValid && percent.IsValid && (!HasTimed || durationSeconds > 0f);

    internal static bool IsMagnitude(float value) => value >= 0f && !float.IsInfinity(value);
}

[Serializable]
public struct FoodInstantEffects
{
    [Min(0), Tooltip("HP points rounded to the nearest integer. Stops at current maximum HP.")]
    public float health;
    [Min(0), Tooltip("Stamina points. Stops at current maximum stamina.")]
    public float stamina;
}

[Serializable]
public struct FoodFlatEffects
{
    [Min(0), Tooltip("Maximum HP points. Default total cap 1000. An increase does not restore HP.")]
    public float maxHealth;
    [Min(0), Tooltip("Maximum stamina points. Default total cap 1000. An increase does not restore stamina.")]
    public float maxStamina;
    [Min(0), Tooltip("Added weapon damage before the character's damage multiplier. Default bonus cap 500.")]
    public float attack;
    [Min(0), Tooltip("Defense points. Damage mitigation caps at 75%. Default defense cap 500.")]
    public float defense;
    [Min(0), Tooltip("Added pickaxe power. Default bonus cap 20. Mining damage rounds down.")]
    public float miningPower;
    [Min(0), Tooltip("Added pickup magnet radius in world units. Default total cap 8.")]
    public float pickupRadius;

    public bool HasValues => maxHealth > 0f || maxStamina > 0f || attack > 0f ||
        defense > 0f || miningPower > 0f || pickupRadius > 0f;

    public bool IsValid => FoodEffectEntry.IsMagnitude(maxHealth) && FoodEffectEntry.IsMagnitude(maxStamina) &&
        FoodEffectEntry.IsMagnitude(attack) && FoodEffectEntry.IsMagnitude(defense) &&
        FoodEffectEntry.IsMagnitude(miningPower) && FoodEffectEntry.IsMagnitude(pickupRadius);
}

[Serializable]
public struct FoodPercentEffects
{
    [Header("Relative Increases (%)")]
    [Min(0), Tooltip("10 adds 10% to movement speed. Default total speed cap 20.")]
    public float moveSpeed;
    [Min(0), Tooltip("10 adds 10% to attack rate. Stat multiplier caps at 2 and attack cooldown floors at 0.12 seconds.")]
    public float attackSpeed;
    [Min(0), Tooltip("10 adds 10% to mining rate. Stat multiplier caps at 2 and mining cooldown floors at 0.15 seconds.")]
    public float miningSpeed;

    [Header("Additive Percentage Points")]
    [Min(0), Tooltip("5 adds 5 percentage points. Final combined critical chance caps at 50%.")]
    public float critChance;
    [Min(0), Tooltip("5 adds 5 percentage points. Final knockback resistance caps at 90%.")]
    public float knockbackResistance;

    [Header("Relative Cost Reduction (%)")]
    [Min(0), Tooltip("10 reduces the stamina cost by 10%. Combined cost multiplier floors at 0.25.")]
    public float staminaCostReduction;

    public bool HasValues => moveSpeed > 0f || attackSpeed > 0f || miningSpeed > 0f || critChance > 0f ||
        knockbackResistance > 0f || staminaCostReduction > 0f;

    public bool IsValid => FoodEffectEntry.IsMagnitude(moveSpeed) && FoodEffectEntry.IsMagnitude(attackSpeed) &&
        FoodEffectEntry.IsMagnitude(miningSpeed) && FoodEffectEntry.IsMagnitude(critChance) &&
        FoodEffectEntry.IsMagnitude(knockbackResistance) && FoodEffectEntry.IsMagnitude(staminaCostReduction);
}
