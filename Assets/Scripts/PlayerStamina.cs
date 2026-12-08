using System;
using UnityEngine;

public class PlayerStamina : MonoBehaviour
{
    public enum state
    {
        normal,
        exhausted,
        passout
    }

    [Header("Stats Dependency")]
    [SerializeField] private CharacterStats characterStats;

    [Header("Stamina Settings")]
    [SerializeField] private float max = 270f;
    [Tooltip("Tạm tắt cơ chế tiêu hao Stamina cho tới giai đoạn cân bằng 100 tầng.")]
    [SerializeField] private bool enableStaminaConsumption = false;

    private float currentStamina;
    private state statePlayer;
    public static PlayerStamina Instance;
    public static event Action<float, float> onStaminaChanged;
    public static event Action<state> onStateStaminaChanged;

    public float Max => characterStats != null
        ? Mathf.Max(1f, characterStats.GetValue(StatType.MaxStamina))
        : Mathf.Max(1f, max);
    public float CurrentStamina => currentStamina;
    public state StatePlayer => statePlayer;
    public bool IsConsumptionEnabled => enableStaminaConsumption;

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
        currentStamina = Max;
        statePlayer = state.normal;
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
        SyncCurrentStaminaWithMax(emitEvent: true);
    }

    public void SetConsumptionEnabled(bool enabled)
    {
        enableStaminaConsumption = enabled;
    }

    // Tương thích ngược SaveManager cũ: khi có CharacterStats, không ghi đè MaxStamina tính toán.
    public void LoadStamina(float current, float legacyMax)
    {
        ResolveCharacterStats();
        if (characterStats == null && legacyMax > 0f)
        {
            max = legacyMax;
        }

        RestoreCurrentStamina(current);
    }

    public void RestoreCurrentStamina(float savedCurrent)
    {
        ResolveCharacterStats();
        float effectiveMax = Max;
        currentStamina = Mathf.Clamp(savedCurrent, 0f, effectiveMax);
        statePlayer = currentStamina <= 0f ? state.exhausted : state.normal;
        onStaminaChanged?.Invoke(currentStamina, effectiveMax);
        onStateStaminaChanged?.Invoke(statePlayer);
    }

    public void RestoreStamina(float amount)
    {
        if (amount <= 0f || statePlayer == state.passout) return;
        float effectiveMax = Max;
        currentStamina = Mathf.Min(effectiveMax, currentStamina + amount);
        if (currentStamina > 0f && statePlayer == state.exhausted)
        {
            statePlayer = state.normal;
            onStateStaminaChanged?.Invoke(statePlayer);
        }
        onStaminaChanged?.Invoke(currentStamina, effectiveMax);
    }

    public void ConsumeStamina(float amount)
    {
        if (!enableStaminaConsumption || amount <= 0f)
        {
            return;
        }

        if (statePlayer == state.passout || (PlayerMovement.instance != null && PlayerMovement.instance.isSleeping))
        {
            return;
        }

        ResolveCharacterStats();
        float costMult = characterStats != null
            ? Mathf.Max(0.25f, characterStats.GetValue(StatType.StaminaCostMultiplier))
            : 1f;
        float finalCost = amount * costMult;

        currentStamina -= finalCost;
        onStaminaChanged?.Invoke(currentStamina, Max);

        if (currentStamina <= -15f)
        {
            statePlayer = state.passout;
            onStateStaminaChanged?.Invoke(statePlayer);
            if (ScreenFader.Instance != null)
            {
                ScreenFader.Instance.TriggerPassOutSleep();
            }
        }
        else if (currentStamina <= 0f && statePlayer != state.exhausted)
        {
            statePlayer = state.exhausted;
            onStateStaminaChanged?.Invoke(statePlayer);
        }
    }

    public void ResetStamina()
    {
        ResolveCharacterStats();
        float effectiveMax = Max;
        if (statePlayer == state.passout) currentStamina = effectiveMax * 0.5f;
        else currentStamina = effectiveMax;

        onStaminaChanged?.Invoke(currentStamina, effectiveMax);
        statePlayer = state.normal;
        onStateStaminaChanged?.Invoke(statePlayer);
    }

    public void NotifyCurrentStamina()
    {
        onStaminaChanged?.Invoke(currentStamina, Max);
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
        if (statType != StatType.MaxStamina) return;
        SyncCurrentStaminaWithMax(emitEvent: true);
    }

    private void SyncCurrentStaminaWithMax(bool emitEvent)
    {
        float effectiveMax = Max;
        if (currentStamina > effectiveMax)
        {
            currentStamina = effectiveMax;
        }

        if (emitEvent)
        {
            onStaminaChanged?.Invoke(currentStamina, effectiveMax);
        }
    }
}

