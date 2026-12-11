using UnityEngine;

// Pure C# Resolver kết hợp MiningToolData (hoặc fallback suy luận cấp cuốc) với CharacterStats.
public static class MiningStatResolver
{
    public const float MinMiningCooldown = 0.15f;

    public static ResolvedMiningProfile Resolve(ItemData pickaxeItem, IReadOnlyStats stats, float defaultRange = 1.85f)
    {
        int tier;
        int basePower;
        float baseCooldown;
        float staminaCost;
        float range;
        float baseAnimSpeed;
        string displayName;

        if (pickaxeItem != null && pickaxeItem.MiningToolData != null)
        {
            MiningToolData tool = pickaxeItem.MiningToolData;
            displayName = !string.IsNullOrWhiteSpace(tool.ToolName) ? tool.ToolName : pickaxeItem.ItemName;
            tier = tool.ToolTier;
            basePower = tool.MiningPower;
            baseCooldown = tool.ActionCooldown;
            staminaCost = tool.StaminaCost;
            range = tool.MiningRange;
            baseAnimSpeed = tool.AnimationSpeed;
        }
        else
        {
            tier = ResolveFallbackTier(pickaxeItem);
            basePower = tier switch
            {
                >= 5 => 5,
                4 => 4,
                3 => 3,
                2 => 2,
                _ => 1
            };
            baseCooldown = tier switch
            {
                >= 5 => 0.32f,
                4 => 0.36f,
                3 => 0.40f,
                2 => 0.42f,
                _ => 0.45f
            };
            staminaCost = 4f;
            range = Mathf.Max(0.5f, defaultRange);
            baseAnimSpeed = 1.0f;
            displayName = pickaxeItem != null ? pickaxeItem.ItemName : "Cuốc Chim";
        }

        float powerBonus = stats != null ? stats.GetValue(StatType.MiningPowerBonus) : 0f;
        float miningSpeed = stats != null ? Mathf.Clamp(stats.GetValue(StatType.MiningSpeed), 0.5f, 2f) : 1f;
        float yieldBonus = stats != null ? Mathf.Clamp01(stats.GetValue(StatType.MiningYieldBonus)) : 0f;
        float luck = stats != null ? stats.GetValue(StatType.Luck) : 0f;

        return new ResolvedMiningProfile
        {
            ToolDisplayName = displayName,
            ToolTier = Mathf.Max(1, tier),
            BaseToolPower = Mathf.Max(1, basePower),
            MiningDamage = Mathf.Max(1, Mathf.FloorToInt(basePower + powerBonus)),
            Cooldown = Mathf.Max(MinMiningCooldown, baseCooldown / miningSpeed),
            Range = Mathf.Max(0.5f, range),
            StaminaCost = Mathf.Max(0f, staminaCost),
            AnimationSpeed = Mathf.Clamp(baseAnimSpeed * miningSpeed, 0.5f, 2.5f),
            MiningYieldBonus = yieldBonus,
            Luck = luck
        };
    }

    public static int ResolveFallbackTier(ItemData tool)
    {
        if (tool == null) return 1;

        string key = $"{tool.ItemID} {tool.ItemName}".ToLowerInvariant();
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson") ||
            key.Contains("fairy") || key.Contains("frost") || key.Contains("platinum"))
        {
            return 4;
        }
        if (key.Contains("gold") || key.Contains("iron"))
        {
            return 3;
        }
        if (key.Contains("copper"))
        {
            return 2;
        }
        return 1;
    }
}
