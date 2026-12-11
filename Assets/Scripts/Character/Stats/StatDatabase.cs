using System.Collections.Generic;
using UnityEngine;

// Tập trung toàn bộ StatDefinition (default, min, max, tên hiển thị) vào một ScriptableObject duy nhất.
[CreateAssetMenu(fileName = "StatDatabase", menuName = "Character/Stat Database")]
public class StatDatabase : ScriptableObject
{
    [SerializeField] private List<StatDefinition> definitions = new List<StatDefinition>();

    private Dictionary<StatType, StatDefinition> lookup;

    public IReadOnlyList<StatDefinition> Definitions => definitions;

    public bool TryGetDefinition(StatType statType, out StatDefinition definition)
    {
        EnsureLookup();
        return lookup.TryGetValue(statType, out definition);
    }

    public StatDefinition GetDefinition(StatType statType)
    {
        EnsureLookup();
        return lookup.TryGetValue(statType, out StatDefinition def) ? def : null;
    }

    public float GetDefaultValue(StatType statType)
    {
        return TryGetDefinition(statType, out StatDefinition def) ? def.defaultValue : 0f;
    }

    public float GetMinValue(StatType statType)
    {
        return TryGetDefinition(statType, out StatDefinition def) ? def.minValue : float.MinValue;
    }

    public float GetMaxValue(StatType statType)
    {
        return TryGetDefinition(statType, out StatDefinition def) ? def.maxValue : float.MaxValue;
    }

    public void SetDefinitions(List<StatDefinition> newDefinitions)
    {
        definitions = newDefinitions ?? new List<StatDefinition>();
        RebuildLookup();
    }

    public void RebuildLookup()
    {
        if (lookup == null)
        {
            lookup = new Dictionary<StatType, StatDefinition>();
        }
        else
        {
            lookup.Clear();
        }

        if (definitions == null) return;

        for (int i = 0; i < definitions.Count; i++)
        {
            StatDefinition def = definitions[i];
            if (def == null) continue;
            if (!lookup.ContainsKey(def.statType))
            {
                lookup.Add(def.statType, def);
            }
        }
    }

    private void EnsureLookup()
    {
        if (lookup == null || lookup.Count == 0 && definitions != null && definitions.Count > 0)
        {
            RebuildLookup();
        }
    }

    private void OnEnable()
    {
        RebuildLookup();
    }

    private void OnValidate()
    {
        if (definitions == null)
        {
            definitions = new List<StatDefinition>();
            return;
        }

        HashSet<StatType> seen = new HashSet<StatType>();
        for (int i = 0; i < definitions.Count; i++)
        {
            StatDefinition def = definitions[i];
            if (def == null) continue;

            if (def.maxValue < def.minValue)
            {
                def.maxValue = def.minValue;
            }

            def.defaultValue = Mathf.Clamp(def.defaultValue, def.minValue, def.maxValue);
            def.decimalPlaces = Mathf.Clamp(def.decimalPlaces, 0, 2);

            if (!seen.Add(def.statType))
            {
                Debug.LogWarning($"[StatDatabase] Phát hiện trùng StatType '{def.statType}' tại index {i}!", this);
            }
        }

        RebuildLookup();
    }

    // Danh sách định nghĩa chuẩn khớp với giá trị gốc hiện có của dự án (MaxHealth=100, MaxStamina=270, MoveSpeed=8, PickupRadius=2).
    public static List<StatDefinition> CreateDefaultDefinitions()
    {
        return new List<StatDefinition>
        {
            // Survival
            new StatDefinition(StatType.MaxHealth, "Máu tối đa", "Giới hạn lượng máu nhân vật có thể sở hữu.", 100f, 1f, 1000f, false, 0),
            new StatDefinition(StatType.MaxStamina, "Thể lực tối đa", "Giới hạn năng lượng sử dụng cho các hoạt động.", 270f, 1f, 1000f, false, 0),
            new StatDefinition(StatType.MoveSpeed, "Tốc độ di chuyển", "Tốc độ di chuyển của nhân vật trong thế giới.", 8f, 1f, 20f, false, 1),
            new StatDefinition(StatType.HealingMultiplier, "Hệ số hồi phục", "Hệ số nhân lượng máu được hồi phục.", 1f, 0.25f, 3f, true, 0),
            new StatDefinition(StatType.StaminaCostMultiplier, "Hệ số tiêu hao thể lực", "Hệ số tiêu hao thể lực khi dùng công cụ/vũ khí.", 1f, 0.25f, 2f, true, 0),

            // Combat
            new StatDefinition(StatType.AttackBonus, "Sát thương cộng thêm", "Sát thương cộng thêm vào sát thương gốc của vũ khí.", 0f, -50f, 500f, false, 0),
            new StatDefinition(StatType.DamageMultiplier, "Hệ số sát thương", "Hệ số nhân tổng sát thương gây ra.", 1f, 0.1f, 5f, true, 0),
            new StatDefinition(StatType.Defense, "Phòng thủ", "Giảm sát thương nhận vào theo đường cong giảm dần (tối đa 75%).", 0f, 0f, 500f, false, 0),
            new StatDefinition(StatType.AttackSpeed, "Tốc độ đánh", "Hệ số tốc độ tấn công (giảm hồi chiêu và tăng tốc hoạt ảnh).", 1f, 0.5f, 2f, true, 0),
            new StatDefinition(StatType.CriticalChanceBonus, "Tỷ lệ chí mạng cộng thêm", "Điểm phần trăm chí mạng cộng thêm vào vũ khí.", 0f, -0.5f, 0.5f, true, 0),
            new StatDefinition(StatType.CriticalDamageBonus, "Sát thương chí mạng cộng thêm", "Hệ số sát thương chí mạng cộng thêm.", 0f, 0f, 2f, true, 0),
            new StatDefinition(StatType.KnockbackResistance, "Kháng đẩy lùi", "Giảm lực đẩy lùi nhận vào từ đòn tấn công của quái.", 0f, 0f, 0.9f, true, 0),

            // Mining
            new StatDefinition(StatType.MiningPowerBonus, "Sức mạnh đào cộng thêm", "Sức mạnh phá đá cộng thêm vào cuốc chim.", 0f, 0f, 20f, false, 0),
            new StatDefinition(StatType.MiningSpeed, "Tốc độ khai thác", "Hệ số tốc độ vung cuốc và giảm hồi chiêu khai thác.", 1f, 0.5f, 2f, true, 0),
            new StatDefinition(StatType.MiningYieldBonus, "Thưởng sản lượng khai thác", "Cơ hội nhận thêm tài nguyên từ các mỏ quặng thường.", 0f, 0f, 1f, true, 0),

            // Farming
            new StatDefinition(StatType.FarmingSpeed, "Tốc độ làm nông", "Hệ số tốc độ sử dụng công cụ nông trại.", 1f, 0.5f, 2f, true, 0),
            new StatDefinition(StatType.HarvestBonusChance, "Tỷ lệ thu hoạch thêm", "Cơ hội nhận thêm nông sản khi thu hoạch.", 0f, 0f, 1f, true, 0),
            new StatDefinition(StatType.CropQualityBonus, "Thưởng chất lượng nông sản", "Tăng xác suất thu hoạch nông sản phẩm chất cao.", 0f, 0f, 0.5f, true, 0),

            // Fishing
            new StatDefinition(StatType.FishingPowerBonus, "Sức mạnh câu cá", "Bổ trợ sức mạnh và tiến độ cho cần câu.", 0f, 0f, 1f, true, 0),
            new StatDefinition(StatType.FishingLuckBonus, "May mắn câu cá", "Tăng cơ hội gặp cá hiếm khi câu.", 0f, 0f, 0.5f, true, 0),
            new StatDefinition(StatType.FishingControl, "Kiểm soát câu cá", "Tăng độ rộng thanh đỡ cá và ổn định minigame.", 0f, 0f, 1f, true, 0),

            // Utility
            new StatDefinition(StatType.Luck, "May mắn", "Tăng tỉ lệ rơi vật phẩm chịu ảnh hưởng bởi may mắn.", 0f, -0.25f, 0.5f, true, 0),
            new StatDefinition(StatType.PickupRadius, "Bán kính hút vật phẩm", "Phạm vi tự động hút vật phẩm rơi về phía nhân vật.", 2f, 0.5f, 8f, false, 1),
            new StatDefinition(StatType.SellPriceMultiplier, "Hệ số giá bán", "Hệ số nhân doanh thu khi bán nông sản / vật phẩm.", 1f, 0.5f, 2.5f, true, 0)
        };
    }
}
