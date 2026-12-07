using UnityEngine;

// Dữ liệu đóng gói một đòn sát thương trong hệ thống chiến đấu hầm mỏ.
public struct DamageInfo
{
    public int Amount;
    public Vector2 KnockbackDirection;
    public float KnockbackForce;
    public GameObject Attacker;
    public ItemData SourceItem;
    public string SourceName;
    public bool IsCritical;

    public DamageInfo(
        int amount,
        Vector2 knockbackDirection,
        float knockbackForce = 0f,
        GameObject attacker = null,
        ItemData sourceItem = null,
        string sourceName = null,
        bool isCritical = false)
    {
        Amount = Mathf.Max(0, amount);
        KnockbackDirection = knockbackDirection.sqrMagnitude > 0.0001f ? knockbackDirection.normalized : Vector2.zero;
        KnockbackForce = Mathf.Max(0f, knockbackForce);
        Attacker = attacker;
        SourceItem = sourceItem;
        SourceName = sourceName;
        IsCritical = isCritical;
    }
}
