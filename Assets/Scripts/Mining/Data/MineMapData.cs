using UnityEngine;

// ScriptableObject định nghĩa cấu trúc tĩnh của một mẫu bản đồ hầm mỏ (Map Layout).
// Chỉ tham chiếu Prefab (không lưu Transform của đối tượng trong Scene).
[CreateAssetMenu(fileName = "MineMapData", menuName = "Mining/Mine Map Data")]
public class MineMapData : ScriptableObject
{
    [Header("Identity")]
    [Tooltip("Mã định danh duy nhất của mẫu bản đồ (vd: open_chamber, narrow_corridor).")]
    [SerializeField] private string mapId;

    [Tooltip("Tên hiển thị của mẫu bản đồ.")]
    [SerializeField] private string displayName;

    [Tooltip("Phân loại hình thái bản đồ.")]
    [SerializeField] private MineMapLayoutType layoutType = MineMapLayoutType.OpenChamber;

    [Header("Map Prefab")]
    [Tooltip("Prefab chứa Grid, FloorTilemap, WallTilemap, CameraBounds và các MineSpawnPoint.")]
    [SerializeField] private MineMapInstance mapPrefab;

    [Header("Validation & Spawn Guidelines")]
    [Tooltip("Bán kính vùng an toàn quanh EntryPoint (không spawn Enemy bên trong).")]
    [SerializeField, Min(1f)] private float safeZoneRadius = 2.5f;

    [Tooltip("Số lượng đá tối thiểu khuyến nghị cho layout này.")]
    [SerializeField, Min(0)] private int recommendedMinRocks = 6;

    [Tooltip("Số lượng đá tối đa khuyến nghị cho layout này.")]
    [SerializeField, Min(0)] private int recommendedMaxRocks = 18;

    public string MapId => mapId;
    public string DisplayName => displayName;
    public MineMapLayoutType LayoutType => layoutType;
    public MineMapInstance MapPrefab => mapPrefab;
    public float SafeZoneRadius => safeZoneRadius;
    public int RecommendedMinRocks => recommendedMinRocks;
    public int RecommendedMaxRocks => recommendedMaxRocks;

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(mapId))
        {
            mapId = name.ToLower().Replace(" ", "_");
        }

        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = name;
        }

        if (safeZoneRadius < 1f) safeZoneRadius = 1f;
        if (recommendedMinRocks < 0) recommendedMinRocks = 0;
        if (recommendedMaxRocks < recommendedMinRocks) recommendedMaxRocks = recommendedMinRocks;
    }
}
