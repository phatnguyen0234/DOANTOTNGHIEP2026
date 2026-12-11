using UnityEngine;

// Thông số chiến đấu cuối cùng của một đòn đánh sau khi kết hợp WeaponData và CharacterStats.
// Được dùng chung bởi PlayerCombatController và UI chỉ số nhân vật để đảm bảo công thức nhất quán.
public struct ResolvedAttackProfile
{
    public string WeaponDisplayName;
    public int BaseWeaponDamage;
    public int FinalDamage;
    public float Cooldown;
    public float AttacksPerSecond;
    public float Reach;
    public Vector2 HitboxSize;
    public float KnockbackForce;
    public float CritChance;
    public float CritMultiplier;
    public float StaminaCost;
    public float AnimationSpeed;
    public Color SlashColor;
    public float SlashScale;

    // DPS lý thuyết chưa tính chí mạng (FinalDamage / Cooldown)
    public float TheoreticalDps => Cooldown > 0.001f ? FinalDamage / Cooldown : FinalDamage;

    // DPS kỳ vọng có tính chí mạng
    public float ExpectedDps => TheoreticalDps * (1f + CritChance * Mathf.Max(0f, CritMultiplier - 1f));
}
