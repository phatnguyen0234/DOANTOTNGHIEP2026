using System;
using System.Collections;
using UnityEngine;

// Quái vật hầm mỏ với FSM 6 trạng thái (Idle, Patrol, Chase, Attack, Hurt, Dead).
// Hiện thực IDamageable để nhận sát thương và IDropSource để rơi vật phẩm qua DropSystem.
[RequireComponent(typeof(Rigidbody2D))]
public class MineEnemy : MonoBehaviour, IDamageable, IDropSource
{
    private enum EnemyState
    {
        Idle,
        Patrol,
        Chase,
        Attack,
        Hurt,
        Dead
    }

    [Header("Configuration")]
    [SerializeField] private MineEnemyData enemyData;
    [SerializeField] private DropTable dropTableOverride;

    [Header("Components")]
    [SerializeField] private Rigidbody2D rb;
    [SerializeField] private MineEnemySpriteAnimator spriteAnimator;
    [SerializeField] private MineEnemyHealthBar healthBar;
    [SerializeField] private LayerMask obstacleMask;

    public event Action<MineEnemy, DamageInfo> OnDamaged;
    public event Action<MineEnemy, Vector3> OnDied;

    public MineEnemyData Data => enemyData;
    public int CurrentHp => currentHp;
    public int MaxHp => Mathf.Max(1, Mathf.RoundToInt((enemyData != null ? enemyData.MaxHp : 30) * hpMultiplier));
    public bool IsDead => isDead;
    public Transform Transform => transform;

    private EnemyState state = EnemyState.Idle;
    private int currentHp;
    private bool isDead = false;
    private bool isFrozen = false;
    private bool hasConfigured = false;

    // Hệ số độ khó theo tầng (MineFloorData), gán trước Configure để máu khởi đầu tính đúng
    private float hpMultiplier = 1f;
    private float damageMultiplier = 1f;

    private Vector3 spawnOrigin;
    private Vector2 patrolTarget;
    private Vector2 facingDirection = Vector2.down;
    private Vector2 desiredVelocity = Vector2.zero;

    private float stateTimer = 0f;
    private float nextAttackTime = 0f;
    private float nextContactDamageTime = 0f;
    private float patrolStuckTimer = 0f;
    private Vector2 lastPatrolCheckPos;

    private Vector2 knockbackVelocity;
    private float knockbackTimer = 0f;
    private Coroutine attackCoroutine;
    private DamageInfo lastFatalHit;

    private void Awake()
    {
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        if (spriteAnimator == null) spriteAnimator = GetComponentInChildren<MineEnemySpriteAnimator>();
        if (healthBar == null) healthBar = GetComponent<MineEnemyHealthBar>();

        if (rb != null)
        {
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.linearDamping = 6f;
        }

        if (obstacleMask.value == 0)
        {
            int rockLayer = LayerMask.NameToLayer("Rock");
            int defaultMask = 1 << 0;
            obstacleMask = rockLayer >= 0 ? (defaultMask | (1 << rockLayer)) : defaultMask;
        }
    }

    private void Start()
    {
        if (!hasConfigured)
        {
            Configure(dropTableOverride, transform.position);
        }
    }

    public void Configure(DropTable floorDropTableOverride, Vector3 worldSpawnPos)
    {
        hasConfigured = true;
        spawnOrigin = worldSpawnPos;
        transform.position = worldSpawnPos;

        if (floorDropTableOverride != null)
        {
            dropTableOverride = floorDropTableOverride;
        }

        currentHp = MaxHp;
        isDead = false;
        isFrozen = false;
        facingDirection = Vector2.down;

        if (spriteAnimator != null && enemyData != null)
        {
            spriteAnimator.Initialize(enemyData);
        }

        if (healthBar != null)
        {
            healthBar.UpdateHealth(currentHp, MaxHp);
        }

        EnterIdleState();
    }

    public void SetData(MineEnemyData data)
    {
        enemyData = data;
    }

    // Áp hệ số độ khó của tầng; gọi trước Configure để currentHp khởi tạo theo MaxHp đã nhân.
    public void SetDifficulty(float hpMul, float damageMul)
    {
        hpMultiplier = Mathf.Max(0.1f, hpMul);
        damageMultiplier = Mathf.Max(0.1f, damageMul);
    }

    private int ScaleDamage(int baseDamage)
    {
        return Mathf.Max(1, Mathf.RoundToInt(baseDamage * damageMultiplier));
    }

    public void SetFrozen(bool frozen)
    {
        isFrozen = frozen;
        if (frozen)
        {
            desiredVelocity = Vector2.zero;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (attackCoroutine != null)
            {
                StopCoroutine(attackCoroutine);
                attackCoroutine = null;
            }
            if (spriteAnimator != null)
            {
                spriteAnimator.SetTelegraphTint(false, Color.white);
                if (!isDead)
                {
                    spriteAnimator.SetState(MineEnemyAnimState.Idle, facingDirection);
                }
            }
        }
    }

    private void Update()
    {
        if (isDead || enemyData == null) return;

        if (isFrozen || IsGloballyPaused())
        {
            desiredVelocity = Vector2.zero;
            return;
        }

        switch (state)
        {
            case EnemyState.Idle:
                TickIdle();
                break;
            case EnemyState.Patrol:
                TickPatrol();
                break;
            case EnemyState.Chase:
                TickChase();
                break;
            case EnemyState.Hurt:
                TickHurt();
                break;
            case EnemyState.Attack:
                // Được điều khiển bởi AttackRoutine
                break;
        }

        TryApplyContactDamage();
    }

    private void FixedUpdate()
    {
        if (rb == null) return;

        if (isDead || isFrozen || IsGloballyPaused())
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        if (knockbackTimer > 0f)
        {
            knockbackTimer = Mathf.Max(0f, knockbackTimer - Time.fixedDeltaTime);
            rb.linearVelocity = knockbackVelocity;
            knockbackVelocity = Vector2.Lerp(knockbackVelocity, Vector2.zero, Time.fixedDeltaTime * 10f);
            return;
        }

        rb.linearVelocity = desiredVelocity;
    }

    #region FSM States

    private void EnterIdleState()
    {
        state = EnemyState.Idle;
        desiredVelocity = Vector2.zero;
        float minWait = enemyData != null ? enemyData.IdleDurationRange.x : 1f;
        float maxWait = enemyData != null ? enemyData.IdleDurationRange.y : 2f;
        stateTimer = UnityEngine.Random.Range(minWait, maxWait);
        spriteAnimator?.SetState(MineEnemyAnimState.Idle, facingDirection);
    }

    private void TickIdle()
    {
        if (TryDetectPlayer(out _))
        {
            EnterChaseState();
            return;
        }

        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            EnterPatrolState();
        }
    }

    private void EnterPatrolState()
    {
        state = EnemyState.Patrol;
        Vector2 randomOffset = UnityEngine.Random.insideUnitCircle * enemyData.PatrolRadius;
        patrolTarget = (Vector2)spawnOrigin + randomOffset;
        patrolStuckTimer = 0f;
        lastPatrolCheckPos = transform.position;
        stateTimer = 3.0f;
    }

    private void TickPatrol()
    {
        if (TryDetectPlayer(out _))
        {
            EnterChaseState();
            return;
        }

        Vector2 toTarget = patrolTarget - (Vector2)transform.position;
        if (toTarget.magnitude <= 0.25f)
        {
            EnterIdleState();
            return;
        }

        Vector2 moveDir = ComputeSteeredDirection(toTarget.normalized);
        desiredVelocity = moveDir * enemyData.PatrolSpeed;
        UpdateFacingAndWalkAnim(moveDir);

        stateTimer -= Time.deltaTime;
        patrolStuckTimer += Time.deltaTime;
        if (patrolStuckTimer >= 0.55f)
        {
            float moved = Vector2.Distance(transform.position, lastPatrolCheckPos);
            lastPatrolCheckPos = transform.position;
            patrolStuckTimer = 0f;
            if (moved < 0.08f)
            {
                EnterIdleState();
                return;
            }
        }

        if (stateTimer <= 0f)
        {
            EnterIdleState();
        }
    }

    private void EnterChaseState()
    {
        state = EnemyState.Chase;
    }

    private void TickChase()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null || (PlayerHealth.Instance != null && PlayerHealth.Instance.IsKnockedOut))
        {
            EnterIdleState();
            return;
        }

        Vector2 toPlayer = (Vector2)player.transform.position - (Vector2)transform.position;
        float dist = toPlayer.magnitude;

        if (dist > enemyData.LoseAggroRange)
        {
            EnterIdleState();
            return;
        }

        if (dist <= enemyData.AttackRange && Time.time >= nextAttackTime && HasLineOfSightToPlayer(player))
        {
            StartAttack(toPlayer.normalized);
            return;
        }

        if (dist <= 0.45f)
        {
            desiredVelocity = Vector2.zero;
            spriteAnimator?.SetState(MineEnemyAnimState.Idle, toPlayer.normalized);
            return;
        }

        Vector2 moveDir = ComputeSteeredDirection(toPlayer.normalized);
        desiredVelocity = moveDir * enemyData.ChaseSpeed;
        UpdateFacingAndWalkAnim(moveDir);
    }

    private void StartAttack(Vector2 attackDir)
    {
        state = EnemyState.Attack;
        desiredVelocity = Vector2.zero;
        if (attackDir.sqrMagnitude > 0.0001f)
        {
            facingDirection = attackDir.normalized;
        }

        if (attackCoroutine != null)
        {
            StopCoroutine(attackCoroutine);
        }
        attackCoroutine = StartCoroutine(AttackRoutine(facingDirection));
    }

    private IEnumerator AttackRoutine(Vector2 initialDir)
    {
        // 1. Giai đoạn chuẩn bị (Windup + cảnh báo màu cam)
        spriteAnimator?.SetTelegraphTint(true, new Color(1f, 0.72f, 0.35f, 1f));
        spriteAnimator?.SetState(MineEnemyAnimState.Idle, initialDir);

        float windupElapsed = 0f;
        while (windupElapsed < enemyData.AttackWindup)
        {
            if (isDead || isFrozen) yield break;
            windupElapsed += Time.deltaTime;
            yield return null;
        }

        spriteAnimator?.SetTelegraphTint(false, Color.white);

        // Cập nhật hướng mới nhất về phía Player ngay lúc ra đòn
        Vector2 strikeDir = initialDir;
        PlayerMovement player = PlayerMovement.instance;
        if (player != null)
        {
            Vector2 delta = (Vector2)player.transform.position - (Vector2)transform.position;
            if (delta.sqrMagnitude > 0.0001f)
            {
                strikeDir = delta.normalized;
                facingDirection = strikeDir;
            }
        }

        // 2. Ra đòn (Lunge nhẹ + kiểm tra trúng Player)
        spriteAnimator?.SetState(MineEnemyAnimState.Attack, strikeDir, restartIfSame: true);

        bool dealtDamage = false;
        float strikeDuration = Mathf.Max(0.10f, enemyData.LungeDuration);
        float elapsed = 0f;

        while (elapsed < strikeDuration)
        {
            if (isDead || isFrozen) yield break;

            if (enemyData.LungeSpeed > 0f)
            {
                desiredVelocity = strikeDir * enemyData.LungeSpeed;
            }

            if (!dealtDamage)
            {
                dealtDamage = TryDealAttackDamage(strikeDir);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        desiredVelocity = Vector2.zero;
        if (!dealtDamage)
        {
            TryDealAttackDamage(strikeDir);
        }

        nextAttackTime = Time.time + enemyData.AttackCooldown;

        // 3. Recovery ngắn trước khi đuổi tiếp
        yield return new WaitForSeconds(0.18f);

        attackCoroutine = null;
        if (!isDead && !isFrozen)
        {
            EnterChaseState();
        }
    }

    private void TickHurt()
    {
        stateTimer -= Time.deltaTime;
        if (stateTimer <= 0f)
        {
            EnterChaseState();
        }
    }

    #endregion

    #region Damage & Death

    public bool TakeDamage(DamageInfo info)
    {
        if (isDead || info.Amount <= 0) return false;

        currentHp = Mathf.Max(0, currentHp - info.Amount);
        healthBar?.UpdateHealth(currentHp, MaxHp);
        MineCombatFeedback.ShowDamagePopup(transform.position, info.Amount, isPlayerDamage: false, isCritical: info.IsCritical);

        // Hủy đòn windup hiện tại khi bị đánh trúng
        if (attackCoroutine != null)
        {
            StopCoroutine(attackCoroutine);
            attackCoroutine = null;
            spriteAnimator?.SetTelegraphTint(false, Color.white);
        }

        // Áp dụng knockback giảm theo KnockbackResistance
        float resistance = enemyData != null ? enemyData.KnockbackResistance : 0f;
        float effectiveForce = info.KnockbackForce * (1f - resistance);
        if (effectiveForce > 0.05f && info.KnockbackDirection != Vector2.zero)
        {
            knockbackVelocity = info.KnockbackDirection.normalized * effectiveForce;
            knockbackTimer = 0.14f;
        }

        spriteAnimator?.PlayFlash(new Color(1f, 0.45f, 0.45f, 1f), 0.10f);
        OnDamaged?.Invoke(this, info);

        if (currentHp <= 0)
        {
            lastFatalHit = info;
            Die();
            return true;
        }

        state = EnemyState.Hurt;
        desiredVelocity = Vector2.zero;
        stateTimer = enemyData != null ? enemyData.HurtStunDuration : 0.18f;
        spriteAnimator?.SetState(MineEnemyAnimState.Hurt, facingDirection, restartIfSame: true);
        return true;
    }

    private void Die()
    {
        if (isDead) return;
        isDead = true;
        state = EnemyState.Dead;
        desiredVelocity = Vector2.zero;
        knockbackVelocity = Vector2.zero;
        knockbackTimer = 0f;

        if (attackCoroutine != null)
        {
            StopCoroutine(attackCoroutine);
            attackCoroutine = null;
        }

        spriteAnimator?.SetTelegraphTint(false, Color.white);
        healthBar?.SetVisible(false);

        // Tắt toàn bộ Collider để xác quái không cản đường hay gây sát thương nữa
        Collider2D[] colliders = GetComponentsInChildren<Collider2D>(includeInactive: true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null) colliders[i].enabled = false;
        }

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
        }

        // Rơi vật phẩm ngay vị trí quái chết thông qua DropSystem (truyền Luck từ CharacterStats)
        float luck = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.Luck) : 0f;
        DropContext dropCtx = new DropContext(
            source: gameObject,
            player: lastFatalHit.Attacker != null ? lastFatalHit.Attacker : (PlayerMovement.instance != null ? PlayerMovement.instance.gameObject : null),
            tool: lastFatalHit.SourceItem,
            toolLevel: 1,
            dropMultiplier: 1f,
            luck: luck
        );
        DropSystem.TriggerDrop(this, dropCtx);

        Vector3 deathPos = transform.position;
        OnDied?.Invoke(this, deathPos);
        // [SFX-HOOK] Play enemy death sound once at enemy position.
        SFXManager.Instance?.PlayWorld(SFXId.EnemyDie, deathPos);

        StartCoroutine(DeathCleanupRoutine());
    }

    private IEnumerator DeathCleanupRoutine()
    {
        spriteAnimator?.SetState(MineEnemyAnimState.Dead, facingDirection, restartIfSame: true);
        float wait = enemyData != null ? enemyData.DeathDuration : 0.35f;
        yield return new WaitForSeconds(wait);
        Destroy(gameObject);
    }

    #endregion

    #region Helpers

    private bool TryDetectPlayer(out float distance)
    {
        distance = float.MaxValue;
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return false;
        if (PlayerHealth.Instance != null && PlayerHealth.Instance.IsKnockedOut) return false;

        distance = Vector2.Distance(transform.position, player.transform.position);
        if (distance > enemyData.DetectRange) return false;

        return HasLineOfSightToPlayer(player);
    }

    // Kiểm tra xem có vách tường hang động nào chắn giữa quái và Player không.
    // Không tính Rock làm vật cản tầm nhìn để quái canh chốt phía sau cụm đá vẫn phản ứng tự nhiên.
    private bool HasLineOfSightToPlayer(PlayerMovement player)
    {
        if (player == null) return false;

        int rockLayer = LayerMask.NameToLayer("Rock");
        int wallMask = rockLayer >= 0 ? (obstacleMask.value & ~(1 << rockLayer)) : obstacleMask.value;
        if (wallMask == 0) wallMask = 1 << 0;

        Vector2 origin = transform.position;
        Vector2 target = player.transform.position;
        RaycastHit2D[] hits = Physics2D.LinecastAll(origin, target, wallMask);

        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D col = hits[i].collider;
            if (col == null || col.isTrigger) continue;
            if (col.transform.IsChildOf(transform) || col.gameObject == gameObject) continue;
            if (col.transform.IsChildOf(player.transform) || col.gameObject == player.gameObject) continue;
            if (rockLayer >= 0 && col.gameObject.layer == rockLayer) continue;
            if (col.GetComponentInParent<MineEnemy>() != null) continue;

            // Bị vách tường chắn tầm nhìn
            return false;
        }

        return true;
    }

    private bool TryDealAttackDamage(Vector2 strikeDir)
    {
        PlayerMovement player = PlayerMovement.instance;
        PlayerHealth playerHealth = PlayerHealth.Instance;
        if (player == null || playerHealth == null || playerHealth.IsKnockedOut) return false;

        float dist = Vector2.Distance(transform.position, player.transform.position);
        if (dist > enemyData.AttackRange + 0.35f) return false;
        if (!HasLineOfSightToPlayer(player)) return false;

        Vector2 knockDir = ((Vector2)player.transform.position - (Vector2)transform.position);
        if (knockDir.sqrMagnitude <= 0.0001f) knockDir = strikeDir;

        DamageInfo dmg = new DamageInfo(
            amount: ScaleDamage(enemyData.AttackDamage),
            knockbackDirection: knockDir.normalized,
            knockbackForce: enemyData.KnockbackForceToPlayer,
            attacker: gameObject,
            sourceItem: null,
            sourceName: enemyData.DisplayName
        );

        return playerHealth.TakeDamage(dmg);
    }

    private void TryApplyContactDamage()
    {
        if (enemyData.ContactDamage <= 0) return;
        if (state == EnemyState.Hurt || state == EnemyState.Dead) return;
        if (Time.time < nextContactDamageTime) return;

        PlayerMovement player = PlayerMovement.instance;
        PlayerHealth playerHealth = PlayerHealth.Instance;
        if (player == null || playerHealth == null || playerHealth.IsKnockedOut) return;

        float dist = Vector2.Distance(transform.position, player.transform.position);
        if (dist > 0.72f) return;

        Vector2 knockDir = ((Vector2)player.transform.position - (Vector2)transform.position);
        if (knockDir.sqrMagnitude <= 0.0001f) knockDir = Vector2.down;

        DamageInfo dmg = new DamageInfo(
            amount: ScaleDamage(enemyData.ContactDamage),
            knockbackDirection: knockDir.normalized,
            knockbackForce: enemyData.KnockbackForceToPlayer * 0.85f,
            attacker: gameObject,
            sourceItem: null,
            sourceName: enemyData.DisplayName
        );

        if (playerHealth.TakeDamage(dmg))
        {
            nextContactDamageTime = Time.time + 0.75f;
        }
    }

    // Lái trượt tường đơn giản: nếu hướng chéo bị chắn thì thử tách riêng trục X hoặc Y
    private Vector2 ComputeSteeredDirection(Vector2 desiredDir)
    {
        const float probeRadius = 0.28f;
        const float probeDist = 0.45f;

        if (!IsDirectionBlocked(desiredDir, probeRadius, probeDist))
        {
            return desiredDir;
        }

        Vector2 xOnly = new Vector2(Mathf.Sign(desiredDir.x), 0f);
        Vector2 yOnly = new Vector2(0f, Mathf.Sign(desiredDir.y));

        bool preferX = Mathf.Abs(desiredDir.x) >= Mathf.Abs(desiredDir.y);
        Vector2 first = preferX ? xOnly : yOnly;
        Vector2 second = preferX ? yOnly : xOnly;

        if (first.sqrMagnitude > 0.01f && !IsDirectionBlocked(first, probeRadius, probeDist))
        {
            return first;
        }
        if (second.sqrMagnitude > 0.01f && !IsDirectionBlocked(second, probeRadius, probeDist))
        {
            return second;
        }

        return desiredDir;
    }

    private bool IsDirectionBlocked(Vector2 dir, float radius, float distance)
    {
        RaycastHit2D hit = Physics2D.CircleCast(transform.position, radius, dir, distance, obstacleMask);
        return hit.collider != null && hit.collider.gameObject != gameObject;
    }

    private void UpdateFacingAndWalkAnim(Vector2 dir)
    {
        if (dir.sqrMagnitude > 0.0001f)
        {
            facingDirection = dir.normalized;
            spriteAnimator?.SetState(MineEnemyAnimState.Walk, facingDirection);
        }
        else
        {
            spriteAnimator?.SetState(MineEnemyAnimState.Idle, facingDirection);
        }
    }

    private static bool IsGloballyPaused()
    {
        if (MineSystem.Instance != null && MineSystem.Instance.IsTransitioning) return true;
        if (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.HasActiveScreens) return true;
        return false;
    }

    #endregion

    #region IDropSource Implementation

    public DropTable GetDropTable()
    {
        if (dropTableOverride != null) return dropTableOverride;
        return enemyData != null ? enemyData.DefaultDropTable : null;
    }

    public Vector3 GetDropPosition()
    {
        return transform.position;
    }

    public DropContext GetDropContext()
    {
        float luck = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.Luck) : 0f;
        return new DropContext(
            gameObject,
            PlayerMovement.instance != null ? PlayerMovement.instance.gameObject : null,
            null,
            1,
            1f,
            luck);
    }

    #endregion
}
