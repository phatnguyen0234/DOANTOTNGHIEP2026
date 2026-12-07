using UnityEngine;

// ScriptableObject định nghĩa thông số chiến đấu tĩnh cho từng vũ khí (Kiếm, và mở rộng sau cho Cung/Gậy phép).
// Theo đúng mẫu tách dữ liệu của FishingRodData gắn vào ItemData.
[CreateAssetMenu(fileName = "WeaponData_NewSword", menuName = "Combat/Weapon Data")]
public class WeaponData : ScriptableObject
{
    [Header("Basic Information")]
    [Tooltip("Tên hiển thị của vũ khí.")]
    [SerializeField] private string weaponName = "Kiếm Gỗ";

    [Tooltip("Tham chiếu tới ItemData tương ứng trong Inventory (liên kết 2 chiều theo mẫu FishingRodData).")]
    [SerializeField] private ItemData itemData;

    [Header("Combat Stats")]
    [Tooltip("Sát thương cơ bản mỗi đòn đánh.")]
    [SerializeField, Min(1)] private int damage = 12;

    [Tooltip("Thời gian hồi giữa 2 đòn đánh liên tiếp (giây).")]
    [SerializeField, Min(0.1f)] private float attackCooldown = 0.36f;

    [Tooltip("Tầm đánh tính từ tâm nhân vật theo hướng vung vũ khí.")]
    [SerializeField, Min(0.5f)] private float attackRange = 1.35f;

    [Tooltip("Kích thước vùng va chạm (OverlapBox) của nhát chém.")]
    [SerializeField] private Vector2 hitboxSize = new Vector2(1.60f, 1.30f);

    [Tooltip("Lực đẩy lùi quái vật khi đánh trúng.")]
    [SerializeField, Min(0f)] private float knockbackForce = 5.0f;

    [Header("Critical Hit")]
    [Tooltip("Tỉ lệ đánh chí mạng (0..1).")]
    [SerializeField, Range(0f, 1f)] private float critChance = 0.05f;

    [Tooltip("Hệ số nhân sát thương khi chí mạng.")]
    [SerializeField, Min(1f)] private float critMultiplier = 1.5f;

    [Header("Cost & Animation")]
    [Tooltip("Thể lực tiêu hao mỗi đòn (0 nếu chưa bật cơ chế Stamina).")]
    [SerializeField, Min(0f)] private float staminaCost = 0f;

    [Tooltip("Tốc độ phát animation chém trên Animator.")]
    [SerializeField, Min(0.5f)] private float animationSpeed = 1.0f;

    [Header("Slash VFX")]
    [Tooltip("Màu sắc vệt chém đặc trưng theo chất liệu/nguyên tố vũ khí.")]
    [SerializeField] private Color slashColor = new Color(1f, 0.95f, 0.84f, 0.72f);

    [Tooltip("Tỉ lệ phóng to vệt chém.")]
    [SerializeField, Min(0.3f)] private float slashScale = 0.95f;

    [Header("Tooltip Summary")]
    [Tooltip("Ghi chú hiệu ứng/đặc trưng ngắn gọn hiển thị thêm trên Tooltip (tùy chọn).")]
    [SerializeField] private string bonusNote = "";

    public string WeaponName => weaponName;
    public ItemData ItemData => itemData;
    public int Damage => damage;
    public float AttackCooldown => attackCooldown;
    public float AttackRange => attackRange;
    public Vector2 HitboxSize => hitboxSize;
    public float KnockbackForce => knockbackForce;
    public float CritChance => critChance;
    public float CritMultiplier => critMultiplier;
    public float StaminaCost => staminaCost;
    public float AnimationSpeed => animationSpeed;
    public Color SlashColor => slashColor;
    public float SlashScale => slashScale;
    public string BonusNote => bonusNote;

    public string BuildTooltipStatsLine()
    {
        int critPercent = Mathf.RoundToInt(critChance * 100f);
        string line = $"ATK: {damage} | Crit: {critPercent}% | CD: {attackCooldown:0.00}s";
        if (!string.IsNullOrWhiteSpace(bonusNote))
        {
            line += $"\n{bonusNote}";
        }
        return line;
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(weaponName))
        {
            weaponName = itemData != null && !string.IsNullOrWhiteSpace(itemData.ItemName)
                ? itemData.ItemName
                : name;
        }

        damage = Mathf.Max(1, damage);
        attackCooldown = Mathf.Max(0.1f, attackCooldown);
        attackRange = Mathf.Max(0.5f, attackRange);
        hitboxSize.x = Mathf.Max(0.4f, hitboxSize.x);
        hitboxSize.y = Mathf.Max(0.4f, hitboxSize.y);
        knockbackForce = Mathf.Max(0f, knockbackForce);
        critChance = Mathf.Clamp01(critChance);
        critMultiplier = Mathf.Max(1f, critMultiplier);
        staminaCost = Mathf.Max(0f, staminaCost);
        animationSpeed = Mathf.Max(0.5f, animationSpeed);
        slashScale = Mathf.Max(0.3f, slashScale);
    }
}
