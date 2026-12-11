using UnityEngine;

// ScriptableObject đại diện cho dữ liệu tĩnh cấu hình của một Item trong game.
// Chứa các thông tin bất biến như tên, ID, icon, giá bán, max stack.
// Tuyệt đối không lưu trữ dữ liệu runtime (như số lượng hiện có) tại đây.
[CreateAssetMenu(fileName = "NewItemData", menuName = "Farming/Item Data")]
public class ItemData : ScriptableObject
{
    [Header("Basic Information")]
    [Tooltip("Mã định danh duy nhất của Item (Ví dụ: wood, stone, carrot_seed).")]
    [SerializeField] private string itemID;

    [Tooltip("Tên hiển thị trong UI của Item.")]
    [SerializeField] private string itemName;

    [Tooltip("Mô tả chi tiết hoặc công dụng của Item.")]
    [TextArea(2, 4)]
    [SerializeField] private string description;

    [Tooltip("Hình ảnh biểu tượng hiển thị trong Inventory / UI.")]
    [SerializeField] private Sprite icon;

    [Tooltip("Loại Item (Seed, Crop, Tool, Resource,...).")]
    [SerializeField] private ItemType itemType;

    [Header("Tool & Farming Action Settings")]
    [Tooltip("Loại công cụ / hành vi tương tác khi sử dụng item này (Cuốc, Xẻng, Búa, Bình tưới, Hạt giống,...).")]
    [SerializeField] private ToolType toolType = ToolType.None;

    [Tooltip("ID của loại cây trồng tương ứng (dùng khi ItemType là Seed hoặc ToolType là SeedBag).")]
    [SerializeField] private string cropId = "Carrot";

    [Tooltip("Dữ liệu CropData tương ứng để gieo trồng và phát triển cây.")]
    [SerializeField] private CropData cropData;

    [SerializeField] private FertilizerType fertilizerType = FertilizerType.None;

    [Tooltip("Dữ liệu cấu hình cần câu nếu item là cần câu (tùy chọn).")]
    [SerializeField] private FishingRodData rodData;

    [Tooltip("Dữ liệu chỉ số chiến đấu nếu item là vũ khí (Kiếm, Cung, Gậy phép...).")]
    [SerializeField] private WeaponData weaponData;

    [Tooltip("Dữ liệu thông số khai thác nếu item là cuốc chim (Pickaxe).")]
    [SerializeField] private MiningToolData miningToolData;

    [Tooltip("Dữ liệu chỉ số trang bị nếu item là mũ, áo, giày, nhẫn hoặc phụ kiện.")]
    [SerializeField] private EquipmentData equipmentData;

    [Tooltip("Tên Trigger Animator tùy chỉnh để chạy animation khi sử dụng (để trống sẽ dùng mặc định theo ToolType).")]
    [SerializeField] private string animationTrigger = "";

    [Header("Placeable Structure Settings")]
    [Tooltip("Structure category when this item is placed in the world (None for regular items).")]
    [SerializeField] private PlaceableStructureType placeableType = PlaceableStructureType.None;

    [Tooltip("Optional local/fallback prefab used in Play Solo if PlaceableNetworkBridge is not in scene.")]
    [SerializeField] private GameObject placeablePrefab;

    [Header("Stack & Economy")]
    [Tooltip("Số lượng tối đa có thể xếp chồng trong một ô (Tối thiểu là 1).")]
    [SerializeField, Min(1)] private int maxStack = 99;

    [Tooltip("Giá mua tại cửa hàng.")]
    [SerializeField, Min(0)] private int buyPrice = 0;

    [Tooltip("Giá bán cho cửa hàng / Shipping Bin.")]
    [SerializeField, Min(0)] private int sellPrice = 0;

    [Tooltip("Item này có được phép bán không?")]
    [SerializeField] private bool canSell = true;

    #region Public Properties (Encapsulation)

    public string ItemID => itemID;
    public string ItemName => itemName;
    public string Description => description;
    public Sprite Icon => icon;
    public ItemType ItemType => itemType;
    public ToolType ToolType => toolType;
    public string CropId => cropId;
    public CropData CropData => cropData;
    public FertilizerType FertilizerType => fertilizerType;
    public FishingRodData RodData => rodData;
    public WeaponData WeaponData => weaponData;
    public MiningToolData MiningToolData => miningToolData;
    public EquipmentData EquipmentData => equipmentData;
    public string AnimationTrigger => animationTrigger;
    public int MaxStack => maxStack;
    public int BuyPrice => buyPrice;
    public int SellPrice => sellPrice;
    public bool CanSell => canSell;

    public bool IsTool => itemType == ItemType.Tool;
    public bool IsSeed => itemType == ItemType.Seed || toolType == ToolType.SeedBag;
    public bool IsCrop => itemType == ItemType.Crop;
    public bool IsWeapon => itemType == ItemType.Weapon;
    public bool IsEquipment => itemType == ItemType.Equipment;

    public bool IsFertilizer => itemType == ItemType.Fertilizer || toolType == ToolType.FertilizerBag;
    public PlaceableStructureType PlaceableType => placeableType;
    public GameObject PlaceablePrefab => placeablePrefab;
    public bool IsPlaceable => placeableType != PlaceableStructureType.None;

    #endregion

    #region Editor Validation

    private void OnValidate()
    {
        // Đảm bảo maxStack luôn tối thiểu là 1
        if (maxStack < 1)
        {
            maxStack = 1;
        }

        // Đảm bảo giá mua/bán không âm
        if (buyPrice < 0) buyPrice = 0;
        if (sellPrice < 0) sellPrice = 0;

        // Cảnh báo nếu itemID bị để trống trong Editor
        if (string.IsNullOrWhiteSpace(itemID))
        {
            itemID = name.ToLower().Replace(" ", "_");
        }
    }

    #endregion
}
