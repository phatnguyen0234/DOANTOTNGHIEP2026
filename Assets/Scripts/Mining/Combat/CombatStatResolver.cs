using UnityEngine;

// Pure C# Resolver kết hợp thông số tĩnh của vũ khí (WeaponData hoặc fallback theo tier)
// với các chỉ số bổ trợ của nhân vật từ IReadOnlyStats mà không tính trùng sát thương.
public static class CombatStatResolver
{
    public const float MaxCombinedCritChance = 0.50f;
    public const float MinAttackCooldown = 0.12f;

    public static ResolvedAttackProfile Resolve(ItemData weaponItem, IReadOnlyStats stats)
    {
        ResolvedAttackProfile baseProfile = BuildBaseWeaponProfile(weaponItem);
        return ApplyCharacterStats(baseProfile, stats);
    }

    public static ResolvedAttackProfile Resolve(WeaponData weaponData, IReadOnlyStats stats)
    {
        ResolvedAttackProfile baseProfile = BuildFromWeaponData(weaponData);
        return ApplyCharacterStats(baseProfile, stats);
    }

    public static ResolvedAttackProfile ApplyCharacterStats(ResolvedAttackProfile baseProfile, IReadOnlyStats stats)
    {
        float attackBonus = stats != null ? stats.GetValue(StatType.AttackBonus) : 0f;
        float damageMultiplier = stats != null ? Mathf.Max(0.1f, stats.GetValue(StatType.DamageMultiplier)) : 1f;
        float attackSpeed = stats != null ? Mathf.Clamp(stats.GetValue(StatType.AttackSpeed), 0.5f, 2f) : 1f;
        float critChanceBonus = stats != null ? stats.GetValue(StatType.CriticalChanceBonus) : 0f;
        float critDamageBonus = stats != null ? stats.GetValue(StatType.CriticalDamageBonus) : 0f;

        float rawAtk = (baseProfile.BaseWeaponDamage + attackBonus) * damageMultiplier;
        baseProfile.FinalDamage = Mathf.Max(1, Mathf.RoundToInt(rawAtk));

        // Tỷ lệ chí mạng cộng điểm phần trăm (vd: 0.05 + 0.10 = 0.15), clamp [0, 50%]
        baseProfile.CritChance = Mathf.Clamp(baseProfile.CritChance + critChanceBonus, 0f, MaxCombinedCritChance);
        baseProfile.CritMultiplier = Mathf.Max(1f, baseProfile.CritMultiplier + critDamageBonus);

        baseProfile.Cooldown = Mathf.Max(MinAttackCooldown, baseProfile.Cooldown / attackSpeed);
        baseProfile.AttacksPerSecond = baseProfile.Cooldown > 0.001f ? 1f / baseProfile.Cooldown : 0f;
        baseProfile.AnimationSpeed = Mathf.Clamp(baseProfile.AnimationSpeed * attackSpeed, 0.5f, 2.5f);

        return baseProfile;
    }

    private static ResolvedAttackProfile BuildBaseWeaponProfile(ItemData item)
    {
        if (item != null && item.WeaponData != null)
        {
            return BuildFromWeaponData(item.WeaponData);
        }

        if (item == null)
        {
            return new ResolvedAttackProfile
            {
                WeaponDisplayName = "Tay không",
                BaseWeaponDamage = 5,
                FinalDamage = 5,
                Cooldown = 0.45f,
                AttacksPerSecond = 1f / 0.45f,
                Reach = 1.15f,
                HitboxSize = new Vector2(1.2f, 1.0f),
                KnockbackForce = 3.0f,
                CritChance = 0f,
                CritMultiplier = 1.5f,
                StaminaCost = 0f,
                AnimationSpeed = 1.0f,
                SlashColor = new Color(1f, 1f, 1f, 0.65f),
                SlashScale = 0.8f
            };
        }

        int tier = ResolveTier(item);
        string name = string.IsNullOrWhiteSpace(item.ItemName) ? item.name : item.ItemName;

        if (item.ToolType == ToolType.Sword || item.IsWeapon)
        {
            return tier switch
            {
                5 => MakeProfile(name, 46, 0.28f, 1.55f, new Vector2(1.85f, 1.50f), 7.5f, 0.18f, 1.7f, 0f, 1.2f, new Color(0.75f, 0.55f, 1f, 0.72f), 1.05f),
                4 => MakeProfile(name, 34, 0.34f, 1.45f, new Vector2(1.75f, 1.40f), 6.2f, 0.12f, 1.6f, 0f, 1.1f, new Color(1f, 0.88f, 0.38f, 0.72f), 1.0f),
                3 => MakeProfile(name, 25, 0.36f, 1.40f, new Vector2(1.70f, 1.35f), 5.8f, 0.08f, 1.5f, 0f, 1.05f, new Color(0.85f, 0.93f, 1f, 0.70f), 0.98f),
                2 => MakeProfile(name, 18, 0.38f, 1.35f, new Vector2(1.65f, 1.30f), 5.2f, 0.06f, 1.5f, 0f, 1.0f, new Color(1f, 0.72f, 0.45f, 0.70f), 0.95f),
                _ => MakeProfile(name, 12, 0.40f, 1.30f, new Vector2(1.55f, 1.25f), 4.8f, 0.05f, 1.5f, 0f, 1.0f, new Color(1f, 0.96f, 0.85f, 0.68f), 0.92f)
            };
        }

        // Cuốc chim tự vệ (tránh softlock khi người chơi quên mang kiếm)
        int pickaxeDamage = tier switch
        {
            >= 4 => 16,
            3 => 13,
            2 => 10,
            _ => 8
        };

        return MakeProfile(name, pickaxeDamage, 0.50f, 1.25f, new Vector2(1.30f, 1.10f), 4.0f, 0f, 1f, 0f, 1.0f, new Color(0.85f, 0.85f, 0.9f, 0.65f), 0.80f);
    }

    private static ResolvedAttackProfile BuildFromWeaponData(WeaponData wd)
    {
        if (wd == null) return BuildBaseWeaponProfile(null);

        string name = !string.IsNullOrWhiteSpace(wd.WeaponName)
            ? wd.WeaponName
            : (wd.ItemData != null ? wd.ItemData.ItemName : wd.name);

        return MakeProfile(
            name,
            wd.Damage,
            wd.AttackCooldown,
            wd.AttackRange,
            wd.HitboxSize,
            wd.KnockbackForce,
            wd.CritChance,
            wd.CritMultiplier,
            wd.StaminaCost,
            wd.AnimationSpeed,
            wd.SlashColor,
            wd.SlashScale);
    }

    private static ResolvedAttackProfile MakeProfile(
        string displayName,
        int damage,
        float cooldown,
        float reach,
        Vector2 hitboxSize,
        float knockback,
        float critChance,
        float critMultiplier,
        float staminaCost,
        float animSpeed,
        Color slashColor,
        float slashScale)
    {
        float safeCooldown = Mathf.Max(MinAttackCooldown, cooldown);
        return new ResolvedAttackProfile
        {
            WeaponDisplayName = displayName,
            BaseWeaponDamage = Mathf.Max(1, damage),
            FinalDamage = Mathf.Max(1, damage),
            Cooldown = safeCooldown,
            AttacksPerSecond = 1f / safeCooldown,
            Reach = Mathf.Max(0.5f, reach),
            HitboxSize = hitboxSize,
            KnockbackForce = Mathf.Max(0f, knockback),
            CritChance = Mathf.Clamp01(critChance),
            CritMultiplier = Mathf.Max(1f, critMultiplier),
            StaminaCost = Mathf.Max(0f, staminaCost),
            AnimationSpeed = Mathf.Max(0.5f, animSpeed),
            SlashColor = slashColor,
            SlashScale = Mathf.Max(0.3f, slashScale)
        };
    }

    private static int ResolveTier(ItemData item)
    {
        if (item == null) return 1;

        string key = $"{item.ItemID} {item.ItemName}".ToLowerInvariant();
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson") ||
            key.Contains("fairy") || key.Contains("frost") || key.Contains("platinum"))
        {
            return 5;
        }
        if (key.Contains("gold")) return 4;
        if (key.Contains("iron")) return 3;
        if (key.Contains("copper")) return 2;
        return 1;
    }
}
