using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct MineRewardEntry
{
    public ItemData item;
    [Min(1)] public int amount;
}

// ScriptableObject cấu hình chi tiết cho từng tầng hầm mỏ.
// Tách biệt hoàn toàn khỏi MineMapData để cùng một Map Layout có thể tái sử dụng cho nhiều tầng.
[CreateAssetMenu(fileName = "MineFloor_01", menuName = "Mining/Mine Floor Data")]
public class MineFloorData : ScriptableObject
{
    [Header("Floor Identity")]
    [Tooltip("Số thứ tự tầng (bắt đầu từ 1).")]
    [SerializeField, Min(1)] private int floorNumber = 1;

    [Tooltip("Loại tầng quyết định nhịp gameplay.")]
    [SerializeField] private MineFloorType floorType = MineFloorType.Normal;

    [Tooltip("Mẫu bản đồ (MineMapData) sử dụng cho tầng này.")]
    [SerializeField] private MineMapData mapData;

    [Tooltip("Khu vực của tầng (quyết định giao diện, nhóm quái/quặng). Asset cũ thiếu field này mặc định là Earth.")]
    [SerializeField] private MineZone zone = MineZone.Earth;

    [Tooltip("Giao diện khu vực áp lên bản đồ lúc runtime (null = giữ nguyên hình layout).")]
    [SerializeField] private MineZoneTheme theme;

    [Header("Spawn Counts (Min - Max)")]
    [Tooltip("Khoảng số lượng đá thường sinh ra trên tầng.")]
    [SerializeField] private Vector2Int rockCountRange = new Vector2Int(8, 12);

    [Tooltip("Khoảng số lượng quặng sinh ra trên tầng.")]
    [SerializeField] private Vector2Int oreCountRange = new Vector2Int(2, 4);

    [Tooltip("Khoảng số lượng quái vật sinh ra trên tầng.")]
    [SerializeField] private Vector2Int enemyCountRange = new Vector2Int(0, 2);

    [Header("Prefabs & Drop Overrides (Phase 2 & 4)")]
    [SerializeField] private Rock[] rockPrefabs;
    [SerializeField] private DropTable rockDropTable;
    [SerializeField, Min(1)] private int rockDurability = 1;

    [SerializeField] private Rock[] orePrefabs;
    [SerializeField] private DropTable oreDropTable;
    [SerializeField, Min(1)] private int oreDurability = 2;

    [SerializeField] private GameObject[] enemyPrefabs;
    [SerializeField] private DropTable enemyDropTable;

    [Header("Enemy Difficulty Scaling (Phase 8)")]
    [Tooltip("Hệ số nhân máu quái trên tầng này (1 = giữ nguyên MineEnemyData).")]
    [SerializeField, Min(0.1f)] private float enemyHpMultiplier = 1f;

    [Tooltip("Hệ số nhân sát thương quái trên tầng này (1 = giữ nguyên MineEnemyData).")]
    [SerializeField, Min(0.1f)] private float enemyDamageMultiplier = 1f;

    [Header("Exit & Anti-Softlock (Phase 3)")]
    [SerializeField] private MineExitConditionType exitCondition = MineExitConditionType.BreakRocksChance;
    [SerializeField, Range(0f, 1f)] private float exitChancePerRock = 0.2f;
    [SerializeField, Min(1)] private int guaranteedExitAfterRocksBroken = 6;

    [Header("Progression & Reward (Phase 5)")]
    [Tooltip("Tầng này có mở mốc thang máy khi người chơi đặt chân tới không?")]
    [SerializeField] private bool isElevatorCheckpoint = false;

    [Tooltip("Tầng này có rương phần thưởng nhận một lần không?")]
    [SerializeField] private bool hasRewardChest = false;

    [SerializeField] private List<MineRewardEntry> fixedRewards = new List<MineRewardEntry>();

    public int FloorNumber => floorNumber;
    public MineFloorType FloorType => floorType;
    public MineMapData MapData => mapData;
    public MineZone Zone => zone;
    public MineZoneTheme Theme => theme;

    public Vector2Int RockCountRange => rockCountRange;
    public Vector2Int OreCountRange => oreCountRange;
    public Vector2Int EnemyCountRange => enemyCountRange;

    public Rock[] RockPrefabs => rockPrefabs;
    public DropTable RockDropTable => rockDropTable;
    public int RockDurability => rockDurability;

    public Rock[] OrePrefabs => orePrefabs;
    public DropTable OreDropTable => oreDropTable;
    public int OreDurability => oreDurability;

    public GameObject[] EnemyPrefabs => enemyPrefabs;
    public DropTable EnemyDropTable => enemyDropTable;
    public float EnemyHpMultiplier => enemyHpMultiplier;
    public float EnemyDamageMultiplier => enemyDamageMultiplier;

    public MineExitConditionType ExitCondition => exitCondition;
    public float ExitChancePerRock => exitChancePerRock;
    public int GuaranteedExitAfterRocksBroken => guaranteedExitAfterRocksBroken;

    public bool IsElevatorCheckpoint => isElevatorCheckpoint;
    public bool HasRewardChest => hasRewardChest;
    public IReadOnlyList<MineRewardEntry> FixedRewards => fixedRewards;

    private void OnValidate()
    {
        if (floorNumber < 1) floorNumber = 1;

        rockCountRange.x = Mathf.Max(0, rockCountRange.x);
        rockCountRange.y = Mathf.Max(rockCountRange.x, rockCountRange.y);

        oreCountRange.x = Mathf.Max(0, oreCountRange.x);
        oreCountRange.y = Mathf.Max(oreCountRange.x, oreCountRange.y);

        enemyCountRange.x = Mathf.Max(0, enemyCountRange.x);
        enemyCountRange.y = Mathf.Max(enemyCountRange.x, enemyCountRange.y);

        if (rockDurability < 1) rockDurability = 1;
        if (oreDurability < 1) oreDurability = 1;
        enemyHpMultiplier = Mathf.Max(0.1f, enemyHpMultiplier);
        enemyDamageMultiplier = Mathf.Max(0.1f, enemyDamageMultiplier);
        if (guaranteedExitAfterRocksBroken < 1) guaranteedExitAfterRocksBroken = 1;
    }
}
