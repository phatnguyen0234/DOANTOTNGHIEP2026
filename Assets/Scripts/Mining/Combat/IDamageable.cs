using UnityEngine;

// Giao diện chung cho mọi thực thể có thể nhận sát thương trong hầm mỏ (Quái vật, Người chơi...).
public interface IDamageable
{
    bool IsDead { get; }
    Transform Transform { get; }
    bool TakeDamage(DamageInfo info);
}
