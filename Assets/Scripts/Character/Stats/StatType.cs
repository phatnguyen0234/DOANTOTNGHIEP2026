// Định danh toàn bộ chỉ số nhân vật trong hệ thống.
// LƯU Ý: Không thay đổi giá trị số cố định của các enum đã phát hành để đảm bảo tương thích asset và SaveGame.
public enum StatType
{
    // Survival (100 - 199)
    MaxHealth = 100,
    MaxStamina = 101,
    MoveSpeed = 102,
    HealingMultiplier = 103,
    StaminaCostMultiplier = 104,

    // Combat (200 - 299)
    AttackBonus = 200,
    DamageMultiplier = 201,
    Defense = 202,
    AttackSpeed = 203,
    CriticalChanceBonus = 204,
    CriticalDamageBonus = 205,
    KnockbackResistance = 206,

    // Mining (300 - 399)
    MiningPowerBonus = 300,
    MiningSpeed = 301,
    MiningYieldBonus = 302,

    // Farming (400 - 499)
    FarmingSpeed = 400,
    HarvestBonusChance = 401,
    CropQualityBonus = 402,

    // Fishing (500 - 599)
    FishingPowerBonus = 500,
    FishingLuckBonus = 501,
    FishingControl = 502,

    // Utility (600 - 699)
    Luck = 600,
    PickupRadius = 601,
    SellPriceMultiplier = 602
}
