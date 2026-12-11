public enum MineMapLayoutType
{
    OpenChamber,
    NarrowCorridor,
    BranchingPaths,
    OreChamber,
    MonsterDen,
    RewardChamber
}

public enum MineFloorType
{
    Normal = 0,
    Safe = 1
    // 2 (Reward) và 3 (ClearEnemies) đã bị loại bỏ: không tái sử dụng các số này cho giá trị mới.
}

public enum MineExitConditionType
{
    Immediate = 0,
    BreakRocksChance = 1
    // 2 (ClearAllEnemies) đã bị loại bỏ: không tái sử dụng số này cho giá trị mới.
}

// Khu vực hầm mỏ theo dải tầng (Earth 1–40, Ice 41–80, Lava 81–120).
// Giá trị số được serialize vào MineFloorData/MineZoneData: không đổi hay sắp xếp lại.
public enum MineZone
{
    Earth = 0,
    Ice = 1,
    Lava = 2
}

public enum MineSpawnPointType
{
    Entry,
    Exit,
    Rock,
    Ore,
    Enemy,
    RewardChest
}
