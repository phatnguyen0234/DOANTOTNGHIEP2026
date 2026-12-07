using System;
using System.Collections;
using UnityEngine;

// Hệ thống máu (HP) của người chơi (gắn trên Player DontDestroyOnLoad).
// Hỗ trợ i-frames, nhấp nháy phản hồi, knockback an toàn, hồi máu và sự kiện Knockout cho MineSystem.
public class PlayerHealth : MonoBehaviour, IDamageable
{
    public static PlayerHealth Instance { get; private set; }

    [Header("Health Settings")]
    [SerializeField, Min(1)] private int maxHp = 100;
    [SerializeField, Min(0.05f)] private float invincibilityDuration = 0.8f;

    [Header("Hurt Visual Feedback")]
    [SerializeField] private SpriteRenderer targetSpriteRenderer;
    [SerializeField] private Color hurtFlashColor = new Color(1f, 0.35f, 0.35f, 1f);
    [SerializeField, Min(0.03f)] private float blinkInterval = 0.08f;

    public int MaxHp => maxHp;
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

        currentHp = Mathf.Max(1, maxHp);
        CacheSpriteRenderer();
    }

    private void OnDestroy()
    {
        RestoreSpriteColor();
        if (Instance == this)
        {
            Instance = null;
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

        currentHp = Mathf.Max(0, currentHp - info.Amount);

        MineCombatFeedback.ShowDamagePopup(transform.position, info.Amount, isPlayerDamage: true);

        if (movement != null && info.KnockbackForce > 0f && info.KnockbackDirection != Vector2.zero)
        {
            movement.ApplyKnockback(info.KnockbackDirection, info.KnockbackForce, 0.14f);
        }

        OnDamaged?.Invoke(info);
        OnHealthChanged?.Invoke(currentHp, maxHp);

        if (currentHp <= 0)
        {
            TriggerKnockout(info);
        }
        else
        {
            StartInvincibility();
        }

        return true;
    }

    public void Heal(int amount)
    {
        if (amount <= 0 || isKnockedOut) return;

        int previous = currentHp;
        currentHp = Mathf.Min(maxHp, currentHp + amount);
        int actualHealed = currentHp - previous;

        if (actualHealed > 0)
        {
            MineCombatFeedback.ShowHealPopup(transform.position, actualHealed);
            OnHealed?.Invoke(actualHealed);
            OnHealthChanged?.Invoke(currentHp, maxHp);
        }
    }

    public void ResetFullHealth()
    {
        StopInvincibility();
        isKnockedOut = false;
        externalInvulnerableCount = 0;
        currentHp = Mathf.Max(1, maxHp);
        OnHealthChanged?.Invoke(currentHp, maxHp);
    }

    public void Revive(float hpRatio = 1f)
    {
        StopInvincibility();
        isKnockedOut = false;
        externalInvulnerableCount = 0;
        currentHp = Mathf.Clamp(Mathf.RoundToInt(maxHp * Mathf.Clamp01(hpRatio)), 1, Mathf.Max(1, maxHp));
        OnHealthChanged?.Invoke(currentHp, maxHp);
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
        OnHealthChanged?.Invoke(currentHp, maxHp);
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
