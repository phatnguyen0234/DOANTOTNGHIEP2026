using System;
using System.Collections.Generic;
using UnityEngine;

// Điều khiển tấn công cận chiến của người chơi trong Scene Mine.unity.
// Hỗ trợ đầy đủ nhóm Kiếm (ToolType.Sword) và Cuốc chim tự vệ (ToolType.Pickaxe) với công thức theo cấp vật phẩm.
public class PlayerCombatController : MonoBehaviour
{
    private struct WeaponProfile
    {
        public int Damage;
        public float Cooldown;
        public float Reach;
        public Vector2 HitboxSize;
        public float KnockbackForce;
        public float CritChance;
        public float CritMultiplier;
        public float StaminaCost;
        public float AnimationSpeed;
        public Color SlashColor;
        public float SlashScale;
    }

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
        WeaponProfile profile = ResolveWeaponProfile(weapon);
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
        WeaponProfile profile = ResolveWeaponProfile(weapon);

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
                ? Mathf.Max(1, Mathf.RoundToInt(profile.Damage * profile.CritMultiplier))
                : profile.Damage;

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
            }
        }

        return true;
    }

    private void SpawnSlashVisual(Vector2 position, Vector2 direction, WeaponProfile profile)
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

    private void EnsureEnemyLayerMask()
    {
        if (enemyLayerMask.value != 0) return;

        int enemyLayer = LayerMask.NameToLayer("Enemy");
        enemyLayerMask = enemyLayer >= 0 ? (1 << enemyLayer) : ~0;
    }

    // Ưu tiên đọc trực tiếp từ WeaponData (ScriptableObject); fallback theo tier tên nếu vũ khí chưa gắn WeaponData
    private static WeaponProfile ResolveWeaponProfile(ItemData item)
    {
        if (item != null && item.WeaponData != null)
        {
            WeaponData wd = item.WeaponData;
            return new WeaponProfile
            {
                Damage = wd.Damage,
                Cooldown = wd.AttackCooldown,
                Reach = wd.AttackRange,
                HitboxSize = wd.HitboxSize,
                KnockbackForce = wd.KnockbackForce,
                CritChance = wd.CritChance,
                CritMultiplier = wd.CritMultiplier,
                StaminaCost = wd.StaminaCost,
                AnimationSpeed = wd.AnimationSpeed,
                SlashColor = wd.SlashColor,
                SlashScale = wd.SlashScale
            };
        }

        int tier = ResolveTier(item);

        if (item != null && (item.ToolType == ToolType.Sword || item.IsWeapon))
        {
            return tier switch
            {
                5 => new WeaponProfile
                {
                    Damage = 46,
                    Cooldown = 0.28f,
                    Reach = 1.55f,
                    HitboxSize = new Vector2(1.85f, 1.50f),
                    KnockbackForce = 7.5f,
                    CritChance = 0.18f,
                    CritMultiplier = 1.7f,
                    StaminaCost = 0f,
                    AnimationSpeed = 1.2f,
                    SlashColor = new Color(0.75f, 0.55f, 1f, 0.72f),
                    SlashScale = 1.05f
                },
                4 => new WeaponProfile
                {
                    Damage = 34,
                    Cooldown = 0.34f,
                    Reach = 1.45f,
                    HitboxSize = new Vector2(1.75f, 1.40f),
                    KnockbackForce = 6.2f,
                    CritChance = 0.12f,
                    CritMultiplier = 1.6f,
                    StaminaCost = 0f,
                    AnimationSpeed = 1.1f,
                    SlashColor = new Color(1f, 0.88f, 0.38f, 0.72f),
                    SlashScale = 1.0f
                },
                3 => new WeaponProfile
                {
                    Damage = 25,
                    Cooldown = 0.36f,
                    Reach = 1.40f,
                    HitboxSize = new Vector2(1.70f, 1.35f),
                    KnockbackForce = 5.8f,
                    CritChance = 0.08f,
                    CritMultiplier = 1.5f,
                    StaminaCost = 0f,
                    AnimationSpeed = 1.05f,
                    SlashColor = new Color(0.85f, 0.93f, 1f, 0.70f),
                    SlashScale = 0.98f
                },
                2 => new WeaponProfile
                {
                    Damage = 18,
                    Cooldown = 0.38f,
                    Reach = 1.35f,
                    HitboxSize = new Vector2(1.65f, 1.30f),
                    KnockbackForce = 5.2f,
                    CritChance = 0.06f,
                    CritMultiplier = 1.5f,
                    StaminaCost = 0f,
                    AnimationSpeed = 1.0f,
                    SlashColor = new Color(1f, 0.72f, 0.45f, 0.70f),
                    SlashScale = 0.95f
                },
                _ => new WeaponProfile
                {
                    Damage = 12,
                    Cooldown = 0.40f,
                    Reach = 1.30f,
                    HitboxSize = new Vector2(1.55f, 1.25f),
                    KnockbackForce = 4.8f,
                    CritChance = 0.05f,
                    CritMultiplier = 1.5f,
                    StaminaCost = 0f,
                    AnimationSpeed = 1.0f,
                    SlashColor = new Color(1f, 0.96f, 0.85f, 0.68f),
                    SlashScale = 0.92f
                }
            };
        }

        // Cuốc chim tự vệ (sát thương thấp hơn kiếm, tránh người chơi bị softlock khi quên mang kiếm)
        int pickaxeDamage = tier switch
        {
            >= 4 => 16,
            3 => 13,
            2 => 10,
            _ => 8
        };

        return new WeaponProfile
        {
            Damage = pickaxeDamage,
            Cooldown = 0.50f,
            Reach = 1.25f,
            HitboxSize = new Vector2(1.30f, 1.10f),
            KnockbackForce = 4.0f,
            CritChance = 0f,
            CritMultiplier = 1f,
            StaminaCost = 0f,
            AnimationSpeed = 1.0f,
            SlashColor = new Color(0.85f, 0.85f, 0.9f, 0.65f),
            SlashScale = 0.80f
        };
    }

    private static int ResolveTier(ItemData item)
    {
        if (item == null) return 1;

        string key = $"{item.ItemID} {item.ItemName}".ToLowerInvariant();
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson") ||
            key.Contains("fairy") || key.Contains("frost") || key.Contains("platinum"))
        {
            return 5;
        }
        if (key.Contains("gold"))
        {
            return 4;
        }
        if (key.Contains("iron"))
        {
            return 3;
        }
        if (key.Contains("copper"))
        {
            return 2;
        }
        return 1;
    }
}
