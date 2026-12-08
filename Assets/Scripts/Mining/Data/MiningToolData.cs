using UnityEngine;

// ScriptableObject định nghĩa thông số khai thác tĩnh cho từng loại cuốc chim (Pickaxe).
// Thiết kế theo cùng mẫu liên kết 2 chiều với ItemData như WeaponData và FishingRodData.
[CreateAssetMenu(fileName = "MiningToolData_NewPickaxe", menuName = "Mining/Mining Tool Data")]
public class MiningToolData : ScriptableObject
{
    [Header("Basic Information")]
    [SerializeField] private string toolName = "Cuốc Chim Gỗ";
    [SerializeField] private ItemData itemData;

    [Header("Mining Stats")]
    [Tooltip("Cấp công cụ tương thích với DropSystem (1 = Gỗ/Đá, 2 = Đồng, 3 = Sắt/Vàng, 4+ = Cao cấp).")]
    [SerializeField, Min(1)] private int toolTier = 1;

    [Tooltip("Sức mạnh phá đá/quặng mỗi nhát đào.")]
    [SerializeField, Min(1)] private int miningPower = 1;

    [Tooltip("Thời gian hồi giữa 2 nhát đào liên tiếp (giây).")]
    [SerializeField, Min(0.15f)] private float actionCooldown = 0.45f;

    [Tooltip("Thể lực tiêu hao mỗi nhát đào.")]
    [SerializeField, Min(0f)] private float staminaCost = 4f;

    [Tooltip("Tầm với tối đa tính từ tâm nhân vật đến tâm khối đá.")]
    [SerializeField, Min(0.5f)] private float miningRange = 1.85f;

    [Tooltip("Tốc độ phát animation vung cuốc cơ bản.")]
    [SerializeField, Min(0.5f)] private float animationSpeed = 1.0f;

    public string ToolName => toolName;
    public ItemData ItemData => itemData;
    public int ToolTier => toolTier;
    public int MiningPower => miningPower;
    public float ActionCooldown => actionCooldown;
    public float StaminaCost => staminaCost;
    public float MiningRange => miningRange;
    public float AnimationSpeed => animationSpeed;

    public void Configure(
        string displayName,
        ItemData linkedItem,
        int tier,
        int power,
        float cooldown,
        float stamina = 4f,
        float range = 1.85f,
        float animSpeed = 1f)
    {
        toolName = displayName;
        itemData = linkedItem;
        toolTier = Mathf.Max(1, tier);
        miningPower = Mathf.Max(1, power);
        actionCooldown = Mathf.Max(0.15f, cooldown);
        staminaCost = Mathf.Max(0f, stamina);
        miningRange = Mathf.Max(0.5f, range);
        animationSpeed = Mathf.Max(0.5f, animSpeed);
    }

    public string BuildTooltipStatsLine()
    {
        return $"Mining Power: {miningPower} | Tier: {toolTier} | CD: {actionCooldown:0.00}s";
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(toolName))
        {
            toolName = itemData != null && !string.IsNullOrWhiteSpace(itemData.ItemName)
                ? itemData.ItemName
                : name;
        }

        toolTier = Mathf.Max(1, toolTier);
        miningPower = Mathf.Max(1, miningPower);
        actionCooldown = Mathf.Max(0.15f, actionCooldown);
        staminaCost = Mathf.Max(0f, staminaCost);
        miningRange = Mathf.Max(0.5f, miningRange);
        animationSpeed = Mathf.Max(0.5f, animationSpeed);
    }
}
