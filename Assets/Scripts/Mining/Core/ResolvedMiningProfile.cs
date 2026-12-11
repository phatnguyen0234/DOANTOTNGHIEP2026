using UnityEngine;

// Thông số khai thác cuối cùng sau khi kết hợp MiningToolData và CharacterStats.
public struct ResolvedMiningProfile
{
    public string ToolDisplayName;
    public int ToolTier;
    public int BaseToolPower;
    public int MiningDamage;
    public float Cooldown;
    public float Range;
    public float StaminaCost;
    public float AnimationSpeed;
    public float MiningYieldBonus;
    public float Luck;

    public int CalculateHitsRequired(int oreDurability)
    {
        if (oreDurability <= 0) return 0;
        int dmg = Mathf.Max(1, MiningDamage);
        return Mathf.CeilToInt((float)oreDurability / dmg);
    }
}
