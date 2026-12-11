using System;
using System.Collections.Generic;
using UnityEngine;

// Một bậc quặng trong khu vực: từ tầng fromFloor trở đi dùng bộ quặng + drop table + độ bền này.
[Serializable]
public class MineZoneOreTier
{
    [Min(1)] public int fromFloor = 1;
    public Rock[] orePrefabs = Array.Empty<Rock>();
    public DropTable oreDropTable;
    [Min(1)] public int oreDurability = 2;
}

// Một bậc quái trong khu vực: từ tầng fromFloor trở đi sinh các quái này (lặp prefab để tăng tỉ lệ xuất hiện).
[Serializable]
public class MineZoneEnemyTier
{
    [Min(1)] public int fromFloor = 1;
    public GameObject[] enemyPrefabs = Array.Empty<GameObject>();
}

// Cấu hình một khu vực hầm mỏ (Earth / Ice / Lava) dùng làm ĐẦU VÀO cho MinePhase8Builder.
// Builder đọc asset này để sinh MineFloorData cho mọi tầng trong dải [startFloor, endFloor];
// chỉnh khu vực ở đây rồi chạy lại builder, không sửa tay từng MineFloor_xx.
[CreateAssetMenu(fileName = "MineZone_Earth", menuName = "Mining/Mine Zone Data")]
public class MineZoneData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private MineZone zone = MineZone.Earth;
    [SerializeField] private string displayName = "Earth Zone";
    [SerializeField, Min(1)] private int startFloor = 1;
    [SerializeField, Min(1)] private int endFloor = 40;

    [Tooltip("Giao diện khu vực (tile, pha lê, ánh sáng); builder chép vào từng MineFloorData.")]
    [SerializeField] private MineZoneTheme theme;

    [Header("Layout")]
    [Tooltip("Chu kỳ bản đồ lặp lại theo tầng: tầng f dùng layoutCycle[(f - 1) % Count]. Ô rỗng = dùng tầng an toàn.")]
    [SerializeField] private List<MineMapData> layoutCycle = new List<MineMapData>();

    [Tooltip("Bản đồ cho tầng an toàn (không đá, không quái, lối xuống mở ngay).")]
    [SerializeField] private MineMapData safeMap;

    [Tooltip("Tầng an toàn khi floor % safeFloorInterval == safeFloorOffset (vd. 10 và 5 → 5, 15, 25...). Interval 0 = tắt.")]
    [SerializeField, Min(0)] private int safeFloorInterval = 10;
    [SerializeField, Min(0)] private int safeFloorOffset = 5;

    [Header("Rocks")]
    [SerializeField] private Rock[] rockPrefabs = Array.Empty<Rock>();
    [SerializeField] private DropTable rockDropTable;
    [Tooltip("Độ bền đá thường ở đầu và cuối khu vực (nội suy tuyến tính).")]
    [SerializeField] private Vector2Int rockDurabilityStartEnd = new Vector2Int(1, 1);

    [Header("Ores")]
    [Tooltip("Các bậc quặng sắp theo fromFloor tăng dần; tầng dùng bậc cuối cùng có fromFloor <= tầng. " +
             "Lặp lại prefab trong orePrefabs để tăng tỉ lệ xuất hiện; oreDropTable để trống = mỗi quặng dùng drop table riêng của prefab.")]
    [SerializeField] private List<MineZoneOreTier> oreTiers = new List<MineZoneOreTier>();

    [Header("Enemies")]
    [Tooltip("Các bậc quái sắp theo fromFloor tăng dần; tầng dùng bậc cuối cùng có fromFloor <= tầng.")]
    [SerializeField] private List<MineZoneEnemyTier> enemyTiers = new List<MineZoneEnemyTier>();

    [Tooltip("Dự phòng khi enemyTiers rỗng.")]
    [SerializeField] private GameObject[] enemyPrefabs = Array.Empty<GameObject>();

    [Tooltip("Để trống = mỗi quái rơi theo defaultDropTable riêng trong MineEnemyData.")]
    [SerializeField] private DropTable enemyDropTable;
    [Tooltip("Số quái cộng thêm so với mức chuẩn của layout ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2Int enemyCountBonusStartEnd = new Vector2Int(0, 2);
    [Tooltip("Hệ số máu quái ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2 enemyHpMultiplierStartEnd = new Vector2(1f, 1.8f);
    [Tooltip("Hệ số sát thương quái ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2 enemyDamageMultiplierStartEnd = new Vector2(1f, 1.5f);

    [Header("Density & Exit")]
    [Tooltip("Hệ số số lượng quặng so với mức chuẩn của layout ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2 oreDensityStartEnd = new Vector2(1f, 1.2f);
    [Tooltip("Xác suất mở lối xuống mỗi viên đá ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2 exitChanceStartEnd = new Vector2(0.15f, 0.12f);
    [Tooltip("Số đá phải phá để chắc chắn mở lối xuống ở đầu (x) và cuối (y) khu vực.")]
    [SerializeField] private Vector2Int guaranteedExitStartEnd = new Vector2Int(10, 13);

    [Tooltip("Phiên bản nội dung gợi ý builder đã áp (builder chỉ nâng cấp một lần khi có nội dung mới).")]
    [SerializeField, HideInInspector] private int seedVersion = 0;

    public int SeedVersion => seedVersion;
    public MineZone Zone => zone;
    public string DisplayName => displayName;
    public int StartFloor => startFloor;
    public int EndFloor => endFloor;
    public MineZoneTheme Theme => theme;

    public IReadOnlyList<MineMapData> LayoutCycle => layoutCycle;
    public MineMapData SafeMap => safeMap;
    public int SafeFloorInterval => safeFloorInterval;
    public int SafeFloorOffset => safeFloorOffset;

    public Rock[] RockPrefabs => rockPrefabs;
    public DropTable RockDropTable => rockDropTable;
    public Vector2Int RockDurabilityStartEnd => rockDurabilityStartEnd;

    public IReadOnlyList<MineZoneOreTier> OreTiers => oreTiers;

    public IReadOnlyList<MineZoneEnemyTier> EnemyTiers => enemyTiers;
    public GameObject[] EnemyPrefabs => enemyPrefabs;
    public DropTable EnemyDropTable => enemyDropTable;
    public Vector2Int EnemyCountBonusStartEnd => enemyCountBonusStartEnd;
    public Vector2 EnemyHpMultiplierStartEnd => enemyHpMultiplierStartEnd;
    public Vector2 EnemyDamageMultiplierStartEnd => enemyDamageMultiplierStartEnd;

    public Vector2 OreDensityStartEnd => oreDensityStartEnd;
    public Vector2 ExitChanceStartEnd => exitChanceStartEnd;
    public Vector2Int GuaranteedExitStartEnd => guaranteedExitStartEnd;

    public bool ContainsFloor(int floorNumber)
    {
        return floorNumber >= startFloor && floorNumber <= endFloor;
    }

    // Tiến độ 0..1 của tầng trong khu vực, dùng để nội suy độ khó.
    public float GetProgress(int floorNumber)
    {
        if (endFloor <= startFloor) return 0f;
        return Mathf.Clamp01((floorNumber - startFloor) / (float)(endFloor - startFloor));
    }

    public bool IsSafeFloor(int floorNumber)
    {
        return safeFloorInterval > 0 && floorNumber % safeFloorInterval == safeFloorOffset % safeFloorInterval;
    }

    // Lấy bản đồ theo chu kỳ; trả null nếu chu kỳ rỗng.
    public MineMapData GetLayoutForFloor(int floorNumber)
    {
        if (layoutCycle == null || layoutCycle.Count == 0) return null;
        int index = (Mathf.Max(1, floorNumber) - 1) % layoutCycle.Count;
        return layoutCycle[index];
    }

    // Bậc quặng áp dụng cho tầng: bậc cuối có fromFloor <= floorNumber, hoặc bậc đầu tiên nếu chưa tới bậc nào.
    public MineZoneOreTier GetOreTier(int floorNumber)
    {
        if (oreTiers == null || oreTiers.Count == 0) return null;

        MineZoneOreTier best = null;
        for (int i = 0; i < oreTiers.Count; i++)
        {
            MineZoneOreTier tier = oreTiers[i];
            if (tier == null) continue;
            if (tier.fromFloor <= floorNumber && (best == null || tier.fromFloor >= best.fromFloor))
            {
                best = tier;
            }
        }
        return best ?? oreTiers[0];
    }

    // Danh sách quái cho tầng: bậc cuối có fromFloor <= floorNumber; không có bậc nào thì dùng enemyPrefabs dự phòng.
    public GameObject[] GetEnemyPrefabs(int floorNumber)
    {
        MineZoneEnemyTier best = null;
        if (enemyTiers != null)
        {
            for (int i = 0; i < enemyTiers.Count; i++)
            {
                MineZoneEnemyTier tier = enemyTiers[i];
                if (tier == null || tier.enemyPrefabs == null || tier.enemyPrefabs.Length == 0) continue;
                if (tier.fromFloor <= floorNumber && (best == null || tier.fromFloor >= best.fromFloor))
                {
                    best = tier;
                }
            }

            if (best == null)
            {
                for (int i = 0; i < enemyTiers.Count; i++)
                {
                    MineZoneEnemyTier tier = enemyTiers[i];
                    if (tier != null && tier.enemyPrefabs != null && tier.enemyPrefabs.Length > 0) { best = tier; break; }
                }
            }
        }

        return best != null ? best.enemyPrefabs : (enemyPrefabs ?? Array.Empty<GameObject>());
    }

    private void OnValidate()
    {
        if (startFloor < 1) startFloor = 1;
        if (endFloor < startFloor) endFloor = startFloor;
        if (string.IsNullOrWhiteSpace(displayName)) displayName = name;

        rockDurabilityStartEnd.x = Mathf.Max(1, rockDurabilityStartEnd.x);
        rockDurabilityStartEnd.y = Mathf.Max(1, rockDurabilityStartEnd.y);
        guaranteedExitStartEnd.x = Mathf.Max(1, guaranteedExitStartEnd.x);
        guaranteedExitStartEnd.y = Mathf.Max(1, guaranteedExitStartEnd.y);
        enemyHpMultiplierStartEnd.x = Mathf.Max(0.1f, enemyHpMultiplierStartEnd.x);
        enemyHpMultiplierStartEnd.y = Mathf.Max(0.1f, enemyHpMultiplierStartEnd.y);
        enemyDamageMultiplierStartEnd.x = Mathf.Max(0.1f, enemyDamageMultiplierStartEnd.x);
        enemyDamageMultiplierStartEnd.y = Mathf.Max(0.1f, enemyDamageMultiplierStartEnd.y);
    }
}
