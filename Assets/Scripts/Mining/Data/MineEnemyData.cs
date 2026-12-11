using System;
using UnityEngine;

// Bộ khung hình sprite theo 4 hướng cho một trạng thái hoạt ảnh của quái vật.
[Serializable]
public class EnemyDirectionalFrames
{
    public Sprite[] down = Array.Empty<Sprite>();
    public Sprite[] up = Array.Empty<Sprite>();
    public Sprite[] right = Array.Empty<Sprite>();
    public Sprite[] left = Array.Empty<Sprite>();

    public Sprite[] GetFrames(Vector2 direction, out bool flipX)
    {
        flipX = false;

        if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
        {
            if (direction.x >= 0f)
            {
                if (right != null && right.Length > 0) return right;
                if (left != null && left.Length > 0) { flipX = true; return left; }
            }
            else
            {
                if (left != null && left.Length > 0) return left;
                if (right != null && right.Length > 0) { flipX = true; return right; }
            }
        }
        else
        {
            if (direction.y > 0f && up != null && up.Length > 0) return up;
            if (down != null && down.Length > 0) return down;
        }

        if (down != null && down.Length > 0) return down;
        if (right != null && right.Length > 0) return right;
        if (up != null && up.Length > 0) return up;
        if (left != null && left.Length > 0) return left;
        return Array.Empty<Sprite>();
    }

    public bool HasAnyFrame =>
        (down != null && down.Length > 0) ||
        (up != null && up.Length > 0) ||
        (right != null && right.Length > 0) ||
        (left != null && left.Length > 0);
}

// ScriptableObject cấu hình dữ liệu tĩnh cho từng loại quái vật trong hầm mỏ.
[CreateAssetMenu(fileName = "MineEnemyData", menuName = "Mining/Mine Enemy Data")]
public class MineEnemyData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string enemyId = "green_slime";
    [SerializeField] private string displayName = "Slime Xanh";

    [Header("Health & Movement")]
    [SerializeField, Min(1)] private int maxHp = 35;
    [SerializeField, Min(0.1f)] private float patrolSpeed = 1.1f;
    [SerializeField, Min(0.1f)] private float chaseSpeed = 2.0f;
    [SerializeField, Range(0f, 1f)] private float knockbackResistance = 0.1f;

    [Header("Combat")]
    [SerializeField, Min(1)] private int attackDamage = 10;
    [SerializeField, Min(0)] private int contactDamage = 8;
    [SerializeField, Min(0f)] private float knockbackForceToPlayer = 5.5f;
    [SerializeField, Min(0.3f)] private float attackRange = 1.15f;
    [SerializeField, Min(0.05f)] private float attackWindup = 0.30f;
    [SerializeField, Min(0.2f)] private float attackCooldown = 1.0f;
    [SerializeField, Min(0f)] private float lungeSpeed = 4.5f;
    [SerializeField, Min(0f)] private float lungeDuration = 0.12f;

    [Header("AI Perception & Patrol")]
    [SerializeField, Min(1f)] private float detectRange = 5.5f;
    [SerializeField, Min(1.5f)] private float loseAggroRange = 8.0f;
    [SerializeField, Min(0.5f)] private float patrolRadius = 2.5f;
    [SerializeField] private Vector2 idleDurationRange = new Vector2(1.0f, 2.2f);
    [SerializeField, Min(0.05f)] private float hurtStunDuration = 0.18f;
    [SerializeField, Min(0.1f)] private float deathDuration = 0.35f;

    [Header("Drops")]
    [SerializeField] private DropTable defaultDropTable;

    [Header("Visuals & Animation")]
    [SerializeField] private float spriteScale = 1.35f;
    [SerializeField] private Color tintColor = Color.white;
    [SerializeField, Min(1f)] private float idleFps = 6f;
    [SerializeField, Min(1f)] private float walkFps = 8f;
    [SerializeField, Min(1f)] private float attackFps = 10f;
    [SerializeField, Min(1f)] private float hurtFps = 10f;
    [SerializeField, Min(1f)] private float deathFps = 8f;

    [SerializeField] private EnemyDirectionalFrames idleFrames = new EnemyDirectionalFrames();
    [SerializeField] private EnemyDirectionalFrames walkFrames = new EnemyDirectionalFrames();
    [SerializeField] private EnemyDirectionalFrames attackFrames = new EnemyDirectionalFrames();
    [SerializeField] private EnemyDirectionalFrames hurtFrames = new EnemyDirectionalFrames();
    [SerializeField] private EnemyDirectionalFrames deathFrames = new EnemyDirectionalFrames();

    public string EnemyId => enemyId;
    public string DisplayName => displayName;

    public int MaxHp => maxHp;
    public float PatrolSpeed => patrolSpeed;
    public float ChaseSpeed => chaseSpeed;
    public float KnockbackResistance => knockbackResistance;

    public int AttackDamage => attackDamage;
    public int ContactDamage => contactDamage;
    public float KnockbackForceToPlayer => knockbackForceToPlayer;
    public float AttackRange => attackRange;
    public float AttackWindup => attackWindup;
    public float AttackCooldown => attackCooldown;
    public float LungeSpeed => lungeSpeed;
    public float LungeDuration => lungeDuration;

    public float DetectRange => detectRange;
    public float LoseAggroRange => loseAggroRange;
    public float PatrolRadius => patrolRadius;
    public Vector2 IdleDurationRange => idleDurationRange;
    public float HurtStunDuration => hurtStunDuration;
    public float DeathDuration => deathDuration;

    public DropTable DefaultDropTable => defaultDropTable;

    public float SpriteScale => spriteScale;
    public Color TintColor => tintColor;
    public float IdleFps => idleFps;
    public float WalkFps => walkFps;
    public float AttackFps => attackFps;
    public float HurtFps => hurtFps;
    public float DeathFps => deathFps;

    public EnemyDirectionalFrames IdleFrames => idleFrames;
    public EnemyDirectionalFrames WalkFrames => walkFrames;
    public EnemyDirectionalFrames AttackFrames => attackFrames;
    public EnemyDirectionalFrames HurtFrames => hurtFrames;
    public EnemyDirectionalFrames DeathFrames => deathFrames;

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(enemyId))
        {
            enemyId = name.ToLowerInvariant().Replace(" ", "_");
        }
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = name;
        }

        maxHp = Mathf.Max(1, maxHp);
        loseAggroRange = Mathf.Max(detectRange + 0.5f, loseAggroRange);
        idleDurationRange.x = Mathf.Max(0.2f, idleDurationRange.x);
        idleDurationRange.y = Mathf.Max(idleDurationRange.x, idleDurationRange.y);
        spriteScale = Mathf.Max(0.25f, spriteScale);
    }
}
