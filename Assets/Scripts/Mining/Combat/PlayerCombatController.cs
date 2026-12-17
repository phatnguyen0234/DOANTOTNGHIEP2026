using System;
using System.Collections.Generic;
using UnityEngine;

// Điều khiển tấn công cận chiến của người chơi trong Scene Mine.unity.
// Sử dụng CombatStatResolver để kết hợp WeaponData với CharacterStats mà không tính trùng sát thương.
public class PlayerCombatController : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private CharacterStats characterStats;

    [Header("Layer Settings")]
    [Tooltip("Layer của quái vật hầm mỏ (mặc định Layer 9: Enemy).")]
    [SerializeField] private LayerMask enemyLayerMask;

    [Header("VFX")]
    [Tooltip("Prefab hiệu ứng vệt chém (tùy chọn; tự tạo runtime nếu chưa gán).")]
    [SerializeField] private MineSlashEffect slashEffectPrefab;

    public event Action<ItemData, Vector2> OnAttackPerformed;
    public event Action<IDamageable, DamageInfo> OnTargetHit;

    private float nextAttackTime = 0f;
    private readonly HashSet<IDamageable> hitTargetsBuffer = new HashSet<IDamageable>();

    public bool IsOnCooldown => Time.time < nextAttackTime;

    private void Awake()
    {
        EnsureEnemyLayerMask();
        ResolveCharacterStats();
    }

    public void Configure(LayerMask enemyMask, MineSlashEffect slashPrefab)
    {
        enemyLayerMask = enemyMask;
        slashEffectPrefab = slashPrefab;
        EnsureEnemyLayerMask();
    }

    public bool HasEnemyNearPoint(Vector3 worldPoint, float searchRadius)
    {
        EnsureEnemyLayerMask();
        Collider2D[] hits = Physics2D.OverlapCircleAll(worldPoint, Mathf.Max(0.1f, searchRadius), enemyLayerMask);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null) continue;
            IDamageable damageable = hits[i].GetComponentInParent<IDamageable>();
            if (damageable != null && !damageable.IsDead)
            {
                return true;
            }
        }
        return false;
    }

    public bool HasEnemyInMeleeRange(Vector3 playerPos, Vector2 direction, ItemData weapon)
    {
        EnsureEnemyLayerMask();
        ResolveCharacterStats();
        ResolvedAttackProfile profile = CombatStatResolver.Resolve(weapon, characterStats);
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.down;
        Vector2 center = (Vector2)playerPos + dir * (profile.Reach * 0.65f);
        float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;

        Collider2D[] hits = Physics2D.OverlapBoxAll(center, profile.HitboxSize, angleDeg, enemyLayerMask);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null) continue;
            IDamageable damageable = hits[i].GetComponentInParent<IDamageable>();
            if (damageable != null && !damageable.IsDead)
            {
                return true;
            }
        }
        return false;
    }

    public bool TryMeleeAttack(WeaponData weaponData, Vector3 targetWorldPos)
    {
        if (weaponData == null || weaponData.ItemData == null) return false;
        return TryMeleeAttack(weaponData.ItemData, targetWorldPos);
    }

    public bool TryMeleeAttack(ItemData weapon, Vector3 targetWorldPos)
    {
        if (weapon == null || Time.time < nextAttackTime) return false;

        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return false;

        EnsureEnemyLayerMask();
        ResolveCharacterStats();
        ResolvedAttackProfile profile = CombatStatResolver.Resolve(weapon, characterStats);

        Vector2 playerPos = player.transform.position;
        Vector2 direction = (Vector2)targetWorldPos - playerPos;
        if (direction.sqrMagnitude <= 0.0001f)
        {
            direction = player.FacingDirection.sqrMagnitude > 0.0001f ? player.FacingDirection : Vector2.down;
        }
        else
        {
            direction.Normalize();
        }

        nextAttackTime = Time.time + profile.Cooldown;

        if (weapon.ToolType == ToolType.Sword || weapon.IsWeapon)
        {
            player.UsingSword(direction, profile.AnimationSpeed);
        }
        else
        {
            player.SetFacingDirection(direction);
        }

        if (profile.StaminaCost > 0f && PlayerStamina.Instance != null)
        {
            PlayerStamina.Instance.ConsumeStamina(profile.StaminaCost);
        }

        SpawnSlashVisual(playerPos + direction * (profile.Reach * 0.45f), direction, profile);
        OnAttackPerformed?.Invoke(weapon, direction);
        // [SFX-HOOK] Play sword swing sound on attack execution.
        SFXManager.Instance?.PlayWorldNetworked(SFXId.SwordSwing, playerPos);

        Vector2 hitboxCenter = playerPos + direction * (profile.Reach * 0.65f);
        float angleDeg = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

        Collider2D[] hits = Physics2D.OverlapBoxAll(hitboxCenter, profile.HitboxSize, angleDeg, enemyLayerMask);
        hitTargetsBuffer.Clear();

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] == null) continue;

            IDamageable target = hits[i].GetComponentInParent<IDamageable>();
            if (target == null || target.IsDead) continue;
            if (target.Transform == player.transform) continue;
            if (!hitTargetsBuffer.Add(target)) continue;

            Vector2 knockDir = (Vector2)target.Transform.position - playerPos;
            if (knockDir.sqrMagnitude <= 0.0001f) knockDir = direction;

            bool isCrit = profile.CritChance > 0f && UnityEngine.Random.value < profile.CritChance;
            int finalDamage = isCrit
                ? Mathf.Max(1, Mathf.RoundToInt(profile.FinalDamage * profile.CritMultiplier))
                : profile.FinalDamage;

            string sourceWeaponName = weapon.WeaponData != null && !string.IsNullOrWhiteSpace(weapon.WeaponData.WeaponName)
                ? weapon.WeaponData.WeaponName
                : weapon.ItemName;

            DamageInfo dmgInfo = new DamageInfo(
                amount: finalDamage,
                knockbackDirection: knockDir.normalized,
                knockbackForce: isCrit ? profile.KnockbackForce * 1.15f : profile.KnockbackForce,
                attacker: player.gameObject,
                sourceItem: weapon,
                sourceName: sourceWeaponName,
                isCritical: isCrit
            );

            if (target.TakeDamage(dmgInfo))
            {
                OnTargetHit?.Invoke(target, dmgInfo);
                // [SFX-HOOK] Play enemy hit sound on confirmed damage.
                SFXManager.Instance?.PlayWorld(SFXId.EnemyHit, target.Transform.position);
            }
        }

        return true;
    }

    private void SpawnSlashVisual(Vector2 position, Vector2 direction, ResolvedAttackProfile profile)
    {
        MineSlashEffect instance;
        if (slashEffectPrefab != null)
        {
            instance = Instantiate(slashEffectPrefab, position, Quaternion.identity);
        }
        else
        {
            GameObject go = new GameObject("MineSlashEffect_Runtime");
            go.transform.position = position;
            instance = go.AddComponent<MineSlashEffect>();
        }

        instance.Play(direction, profile.SlashColor, profile.SlashScale);
    }

    private void ResolveCharacterStats()
    {
        if (characterStats == null)
        {
            characterStats = CharacterStats.Instance;
        }
        if (characterStats == null && PlayerMovement.instance != null)
        {
            characterStats = PlayerMovement.instance.GetComponent<CharacterStats>();
        }
    }

    private void EnsureEnemyLayerMask()
    {
        if (enemyLayerMask.value != 0) return;

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        enemyLayerMask = enemyLayer >= 0 ? (1 << enemyLayer) : ~0;
    }
}
