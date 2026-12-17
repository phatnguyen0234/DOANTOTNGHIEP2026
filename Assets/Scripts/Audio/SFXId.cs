/// <summary>
/// Strongly-typed identifiers for every entry in DOANTOTNGHIEP2026_SFX_Catalog.csv.
/// Values are serialized as integers/bytes in databases and network messages; do not reorder existing values.
/// </summary>
public enum SFXId : byte
{
    None = 0,

    // Shop & Economy
    ShopBuy = 1,
    CoinPayout = 2,
    BinDeposit = 3,

    // Chests & Construction
    ChestOpen = 4,
    ChestClose = 5,
    PlaceStructure = 6,
    ReclaimStructure = 7,

    // Inventory & UI
    ItemPickup = 8,
    UiClick = 9,
    UiError = 10,

    // Farming
    Hoe = 11,
    Water = 12,
    Plant = 13,
    Harvest = 14,
    Fertilizer = 15,
    Shovel = 16,
    Sickle = 17,

    // Wood & Mining
    Axe = 18,
    TreeFall = 19,
    Pickaxe = 20,
    RockBreak = 21,
    BushCut = 22,
    WoodBreak = 23,

    // Fishing
    Cast = 24,
    Bite = 25,
    Hook = 26,
    Reel = 27,
    FishCaught = 28,
    FishEscape = 29,

    // Combat
    SwordSwing = 30,
    EnemyHit = 31,
    EnemyDie = 32,
    PlayerHurt = 33,
    Knockout = 34,

    // Ranch
    AnimalEat = 35,
    AnimalHarvest = 36,
    AnimalPet = 37,
    TameSuccess = 38,
    FeedTrough = 39,

    // World & Movement
    FootstepGrass = 40,
    FootstepWood = 41,
    FootstepStone = 42,
    WaterWade = 43,
    DayTransition = 44,
    LevelUp = 45
}

public enum SFXCategory
{
    UI = 0,
    Economy = 1,
    Structure = 2,
    FarmingTool = 3,
    ResourceGather = 4,
    ResourceDestroy = 5,
    Fishing = 6,
    Combat = 7,
    Ranch = 8,
    Footstep = 9,
    ProgressionWorld = 10
}
