using System;
using System.Collections;
using UnityEngine;

// Hệ thống máu (HP) của người chơi (gắn trên Player DontDestroyOnLoad).
// Hỗ trợ i-frames, nhấp nháy phản hồi, knockback an toàn, hồi máu và sự kiện Knockout cho MineSystem.
public class PlayerHealth : MonoBehaviour, IDamageable
{
    public static PlayerHealth Instance { get; private set; }

    [Header("Stats Dependency")]
    [SerializeField] private CharacterStats characterStats;

    [Header("Health Settings")]
    [SerializeField, Min(1)] private int maxHp = 100;
    [SerializeField, Min(0.05f)] private float invincibilityDuration = 0.8f;

    [Header("Hurt Visual Feedback")]
    [SerializeField] private SpriteRenderer targetSpriteRenderer;
    [SerializeField] private Color hurtFlashColor = new Color(1f, 0.35f, 0.35f, 1f);
    [SerializeField, Min(0.03f)] private float blinkInterval = 0.08f;

    public int MaxHp => characterStats != null
        ? Mathf.Max(1, Mathf.FloorToInt(characterStats.GetValue(StatType.MaxHealth)))
        : Mathf.Max(1, maxHp);
    public int CurrentHp => currentHp;
    public bool IsInvulnerable => isInvulnerable || externalInvulnerableCount > 0;
    public bool IsKnockedOut => isKnockedOut;
    public bool IsDead => isKnockedOut;
    public Transform Transform => transform;

    public event Action<int, int> OnHealthChanged;
    public event Action<DamageInfo> OnDamaged;
    public event Action<int> OnHealed;
    public event Action<string> OnKnockedOut;

    private int currentHp;
    private bool isInvulnerable = false;
    private int externalInvulnerableCount = 0;
    private bool isKnockedOut = false;
    private Coroutine invincibilityCoroutine;
    private Color originalSpriteColor = Color.white;
    private bool hasCachedOriginalColor = false;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(this);
            return;
        }

        ResolveCharacterStats();
        currentHp = Mathf.Max(1, MaxHp);
        CacheSpriteRenderer();
    }

    private void OnEnable()
    {
        ResolveCharacterStats();
        SubscribeStats();
    }

    private void OnDisable()
    {
        UnsubscribeStats();
    }

    private void OnDestroy()
    {
        UnsubscribeStats();
        RestoreSpriteColor();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void BindCharacterStats(CharacterStats stats)
    {
        UnsubscribeStats();
        characterStats = stats;
        SubscribeStats();
        SyncCurrentHpWithMax(emitEvent: true);
    }

    private void ResolveCharacterStats()
    {
        if (characterStats == null)
        {
            characterStats = GetComponent<CharacterStats>();
        }
        if (characterStats == null)
        {
            characterStats = CharacterStats.Instance;
        }
    }

    private void SubscribeStats()
    {
        if (characterStats != null)
        {
            characterStats.OnStatChanged -= HandleStatChanged;
            characterStats.OnStatChanged += HandleStatChanged;
        }
    }

    private void UnsubscribeStats()
    {
        if (characterStats != null)
        {
            characterStats.OnStatChanged -= HandleStatChanged;
        }
    }

    private void HandleStatChanged(StatType statType, float oldValue, float newValue)
    {
        if (statType != StatType.MaxHealth) return;
        SyncCurrentHpWithMax(emitEvent: true);
    }

    // Tăng MaxHp giữ nguyên CurrentHp (tránh hồi máu miễn phí); giảm MaxHp clamp CurrentHp <= MaxHp.
    // Tuyệt đối không tự hồi sinh khi đang Knockout (STAT-10, STAT-11, STAT-20).
    private void SyncCurrentHpWithMax(bool emitEvent)
    {
        int effectiveMax = MaxHp;
        if (isKnockedOut)
        {
            currentHp = 0;
        }
        else if (currentHp > effectiveMax)
        {
            currentHp = effectiveMax;
        }

        if (emitEvent)
        {
            OnHealthChanged?.Invoke(currentHp, effectiveMax);
        }
    }

    public bool TakeDamage(DamageInfo info)
    {
        if (info.Amount <= 0) return false;
        if (isKnockedOut || IsInvulnerable) return false;

        if (MineSystem.Instance != null && MineSystem.Instance.IsTransitioning)
        {
            return false;
        }

        PlayerMovement movement = PlayerMovement.instance != null
            ? PlayerMovement.instance
            : GetComponent<PlayerMovement>();

        if (movement != null && movement.isSleeping)
        {
            return false;
        }

        ResolveCharacterStats();

        // Áp dụng Defense theo đường cong giảm dần (giới hạn 75%, tối thiểu nhận 1 HP)
        float defense = characterStats != null ? characterStats.GetValue(StatType.Defense) : 0f;
        int finalDamage = StatCalculator.CalculateMitigatedDamage(info.Amount, defense);

        // Áp dụng Kháng đẩy lùi (giới hạn tối đa 90%)
        float kbResist = characterStats != null
            ? Mathf.Clamp(characterStats.GetValue(StatType.KnockbackResistance), 0f, 0.9f)
            : 0f;
        float finalKnockback = info.KnockbackForce * (1f - kbResist);

        DamageInfo mitigatedInfo = new DamageInfo(
            amount: finalDamage,
            knockbackDirection: info.KnockbackDirection,
            knockbackForce: finalKnockback,
            attacker: info.Attacker,
            sourceItem: info.SourceItem,
            sourceName: info.SourceName,
            isCritical: info.IsCritical
        );

        currentHp = Mathf.Max(0, currentHp - mitigatedInfo.Amount);

        MineCombatFeedback.ShowDamagePopup(transform.position, mitigatedInfo.Amount, isPlayerDamage: true);

        if (movement != null && mitigatedInfo.KnockbackForce > 0f && mitigatedInfo.KnockbackDirection != Vector2.zero)
        {
            movement.ApplyKnockback(mitigatedInfo.KnockbackDirection, mitigatedInfo.KnockbackForce, 0.14f);
        }

        OnDamaged?.Invoke(mitigatedInfo);
        // [SFX-HOOK] Play player hurt sound on actual damage taken.
        SFXManager.Instance?.PlayLocal(SFXId.PlayerHurt);
        OnHealthChanged?.Invoke(currentHp, MaxHp);

        if (currentHp <= 0)
        {
            TriggerKnockout(mitigatedInfo);
        }
        else if (Application.isPlaying)
        {
            StartInvincibility();
        }

        return true;
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || isKnockedOut) return;

        ResolveCharacterStats();
        float healingMult = characterStats != null
            ? Mathf.Max(0.25f, characterStats.GetValue(StatType.HealingMultiplier))
            : 1f;
        int scaledAmount = Mathf.Max(1, Mathf.RoundToInt(amount * healingMult));

        RestoreHealthPoints(scaledAmount);
    }

    // [MP-HOOK] Configured food restores literal HP points with the existing heal feedback.
    internal void RestoreFoodHealth(float points)
    {
        if (points > 0f && !isKnockedOut)
            RestoreHealthPoints(Mathf.RoundToInt(Mathf.Min(points, MaxHp)));
    }

    private void RestoreHealthPoints(int amount)
    {
        int effectiveMax = MaxHp;
        int previous = currentHp;
        currentHp += Mathf.Min(amount, effectiveMax - currentHp);
        int actualHealed = currentHp - previous;

        if (actualHealed > 0)
        {
            MineCombatFeedback.ShowHealPopup(transform.position, actualHealed);
            OnHealed?.Invoke(actualHealed);
            OnHealthChanged?.Invoke(currentHp, effectiveMax);
        }
    }

    public void RestoreHealth(int savedCurrentHp)
    {
        ResolveCharacterStats();
        int effectiveMax = MaxHp;
        StopInvincibility();
        externalInvulnerableCount = 0;

        if (savedCurrentHp <= 0)
        {
            currentHp = effectiveMax;
            isKnockedOut = false;
        }
        else
        {
            currentHp = Mathf.Clamp(savedCurrentHp, 1, effectiveMax);
            isKnockedOut = false;
        }

        OnHealthChanged?.Invoke(currentHp, effectiveMax);
    }

    public void ResetFullHealth()
    {
        ResolveCharacterStats();
        StopInvincibility();
        isKnockedOut = false;
        externalInvulnerableCount = 0;
        currentHp = Mathf.Max(1, MaxHp);
        OnHealthChanged?.Invoke(currentHp, MaxHp);
    }

    public void Revive(float hpRatio = 1f)
    {
        ResolveCharacterStats();
        int effectiveMax = MaxHp;
        StopInvincibility();
        isKnockedOut = false;
        externalInvulnerableCount = 0;
        currentHp = Mathf.Clamp(Mathf.RoundToInt(effectiveMax * Mathf.Clamp01(hpRatio)), 1, Mathf.Max(1, effectiveMax));
        OnHealthChanged?.Invoke(currentHp, effectiveMax);
    }

    public void SetExternalInvulnerable(bool active)
    {
        if (active)
        {
            externalInvulnerableCount++;
        }
        else
        {
            externalInvulnerableCount = Mathf.Max(0, externalInvulnerableCount - 1);
        }
    }

    public void NotifyCurrentHealth()
    {
        OnHealthChanged?.Invoke(currentHp, MaxHp);
    }

    private void TriggerKnockout(DamageInfo fatalHit)
    {
        if (isKnockedOut) return;
        isKnockedOut = true;
        StopInvincibility();

        string reason = !string.IsNullOrWhiteSpace(fatalHit.SourceName)
            ? $"Bạn đã bị {fatalHit.SourceName} hạ gục!"
            : "Bạn đã bị quái vật hạ gục trong hầm mỏ!";

        OnKnockedOut?.Invoke(reason);
        // [SFX-HOOK] Play knockout sound once when player enters knockout state.
        SFXManager.Instance?.PlayLocal(SFXId.Knockout);
    }

    private void StartInvincibility()
    {
        StopInvincibility();
        invincibilityCoroutine = StartCoroutine(InvincibilityRoutine());
    }

    private void StopInvincibility()
    {
        if (invincibilityCoroutine != null)
        {
            StopCoroutine(invincibilityCoroutine);
            invincibilityCoroutine = null;
        }
        isInvulnerable = false;
        RestoreSpriteColor();
    }

    private IEnumerator InvincibilityRoutine()
    {
        isInvulnerable = true;
        CacheSpriteRenderer();

        float elapsed = 0f;
        bool useHurtTint = true;

        while (elapsed < invincibilityDuration)
        {
            if (targetSpriteRenderer != null)
            {
                if (elapsed < blinkInterval * 1.5f)
                {
                    targetSpriteRenderer.color = hurtFlashColor;
                }
                else
                {
                    Color blinkColor = originalSpriteColor;
                    blinkColor.a = useHurtTint ? 0.45f : 1f;
                    targetSpriteRenderer.color = blinkColor;
                    useHurtTint = !useHurtTint;
                }
            }

            float step = Mathf.Min(blinkInterval, invincibilityDuration - elapsed);
            yield return new WaitForSeconds(step);
            elapsed += step;
        }

        isInvulnerable = false;
        RestoreSpriteColor();
        invincibilityCoroutine = null;
    }

    private void CacheSpriteRenderer()
    {
        if (targetSpriteRenderer == null)
        {
            targetSpriteRenderer = GetComponent<SpriteRenderer>();
            if (targetSpriteRenderer == null)
            {
                targetSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }
        }

        if (targetSpriteRenderer != null && !hasCachedOriginalColor)
        {
            originalSpriteColor = targetSpriteRenderer.color;
            hasCachedOriginalColor = true;
        }
    }

    private void RestoreSpriteColor()
    {
        if (targetSpriteRenderer != null && hasCachedOriginalColor)
        {
            targetSpriteRenderer.color = originalSpriteColor;
        }
    }
}
