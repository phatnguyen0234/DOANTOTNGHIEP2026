using System;
using UnityEngine;

// Giao diện của một khu vực hầm mỏ (Earth / Ice / Lava), áp lên bản đồ lúc runtime bởi MineZoneThemeApplier.
// Giữ nguyên 6 layout prefab: chỉ nhuộm màu / thay hình tile, rải pha lê trang trí và đổi màu ánh sáng toàn cục.
// Tham chiếu Sprite trực tiếp (không cần tạo Tile asset); tile runtime được tạo và cache khi áp theme.
[CreateAssetMenu(fileName = "MineTheme_Earth", menuName = "Mining/Mine Zone Theme")]
public class MineZoneTheme : ScriptableObject
{
    [Header("Floor")]
    [Tooltip("Màu nhân lên toàn bộ FloorTilemap (trắng = giữ nguyên).")]
    [SerializeField] private Color floorTint = Color.white;

    [Tooltip("Nếu có: thay mọi tile sàn của layout bằng các sprite này (chọn ngẫu nhiên ổn định theo ô). Rỗng = giữ tile gốc.")]
    [SerializeField] private Sprite[] floorSpriteOverrides = Array.Empty<Sprite>();

    [Header("Wall")]
    [Tooltip("Màu nhân lên toàn bộ WallTilemap (trắng = giữ nguyên).")]
    [SerializeField] private Color wallTint = Color.white;

    [Tooltip("Nếu có: thay hình tile tường (giữ nguyên kiểu collider của tile gốc). Trống = giữ tile gốc.")]
    [SerializeField] private Sprite wallSpriteOverride;

    [Header("Decor (chỉ hiển thị, không va chạm)")]
    [Tooltip("Sprite pha lê / trang trí rải dọc chân tường trên DecorTilemap.")]
    [SerializeField] private Sprite[] decorSprites = Array.Empty<Sprite>();

    [Tooltip("Xác suất một ô sàn sát tường được rải trang trí.")]
    [SerializeField, Range(0f, 1f)] private float decorDensity = 0.2f;

    [SerializeField] private Color decorTint = Color.white;

    [Header("Global Light 2D")]
    [Tooltip("Bật để đổi màu/cường độ Global Light2D của scene Mine khi vào tầng thuộc khu vực này.")]
    [SerializeField] private bool overrideGlobalLight = false;
    [SerializeField] private Color lightColor = Color.white;
    [SerializeField, Min(0f)] private float lightIntensity = 0.85f;

    public Color FloorTint => floorTint;
    public Sprite[] FloorSpriteOverrides => floorSpriteOverrides;
    public Color WallTint => wallTint;
    public Sprite WallSpriteOverride => wallSpriteOverride;
    public Sprite[] DecorSprites => decorSprites;
    public float DecorDensity => decorDensity;
    public Color DecorTint => decorTint;
    public bool OverrideGlobalLight => overrideGlobalLight;
    public Color LightColor => lightColor;
    public float LightIntensity => lightIntensity;
}
