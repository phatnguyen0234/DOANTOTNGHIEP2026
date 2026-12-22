using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Per-player stamina system with NetworkVariable sync.
/// Owner consumes stamina locally (ServerRpc for validation), all clients receive sync via NetworkVariable.
/// Max stamina and cost multiplier come from CharacterStats when available.
/// Works offline (not spawned) for editor verification and legacy singleplayer paths.
/// Legacy singleton bridge maintained for backward compatibility.
/// </summary>
public partial class PlayerStamina : NetworkBehaviour
{
    public enum StaminaState
    {
        Normal,
        Exhausted,
        PassOut
    }

    [Header("Stats Dependency")]
    [SerializeField] private CharacterStats characterStats;

    [Header("Stamina Settings")]
    [Tooltip("Fallback max stamina used when no CharacterStats is bound.")]
    [SerializeField] private float maxStamina = 270f;
    [SerializeField] private float passOutThreshold = -15f;
    [SerializeField] private float exhaustedThreshold = 0f;
    [Tooltip("Stamina consumption is temporarily disabled until the 100-floor mine balancing pass.")]
    [SerializeField] private bool enableStaminaConsumption = false;

    // NetworkVariables (synced to all clients)
    private NetworkVariable<float> _currentStamina = new NetworkVariable<float>(
        270f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<StaminaState> _staminaState = new NetworkVariable<StaminaState>(
        StaminaState.Normal, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    // Events for UI (owner only fires locally, but all clients can subscribe)
    public static event Action<float, float> onStaminaChanged;      // current, max (legacy name)
    public static event Action<StaminaState> onStateStaminaChanged; // legacy name
    public static event Action<float, float> OnStaminaChanged;      // current, max (new name)
    public static event Action<StaminaState> OnStaminaStateChanged; // new name

    // Properties
    public float MaxStamina => RemoteFoodStaminaLimit > 0f
        ? RemoteFoodStaminaLimit
        : characterStats != null
        ? Mathf.Max(1f, characterStats.GetValue(StatType.MaxStamina))
        : Mathf.Max(1f, maxStamina);
    public float CurrentStamina => _currentStamina.Value;

    // Legacy property aliases for backward compatibility
    public float Max => MaxStamina;                 // Legacy alias for MaxStamina (SaveManager, StaminaUI)
    public float Current => _currentStamina.Value;  // Legacy alias for CurrentStamina

    public StaminaState State => _staminaState.Value;
    public bool IsExhausted => _staminaState.Value == StaminaState.Exhausted;
    public bool IsPassedOut => _staminaState.Value == StaminaState.PassOut;
    public bool IsConsumptionEnabled => enableStaminaConsumption;

    /// <summary>True when this component is a live networked object (not offline / editor test).</summary>
    private bool IsNetworked => IsSpawned && NetworkManager != null && NetworkManager.IsListening;

    // Legacy singleton bridge (non-destructive, per-player)
    private static PlayerStamina _instance;
    public static PlayerStamina Instance
    {
        get
        {
            if (_instance != null) return _instance;
            // [MP-HOOK] Fallback for singleplayer/Play Solo mode without active NetworkBehaviour
            return FindFirstObjectByType<PlayerStamina>();
        }
        private set => _instance = value;
    }

    private void Awake()
    {
        // NetworkVariables are not written here (pre-spawn writes log NGO warnings); OnNetworkSpawn initializes them.
        ResolveCharacterStats();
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

    public override void OnDestroy()
    {
        UnsubscribeStats();
        if (_instance == this)
        {
            Instance = null;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        ResolveCharacterStats();

        if (IsServer)
        {
            // NetworkVariables are server-authoritative; clients receive the initialized values.
            _currentStamina.Value = MaxStamina;
            _staminaState.Value = StaminaState.Normal;
        }

        if (IsOwner)
        {
            Instance = this;
        }

        // Subscribe to NetworkVariable changes
        _currentStamina.OnValueChanged += OnCurrentStaminaChanged;
        _staminaState.OnValueChanged += OnStaminaStateChangedInternal;
    }

    public override void OnNetworkDespawn()
    {
        // [MP-HOOK] Forget the remote owner's food-adjusted limit for this session.
        RemoteFoodStaminaLimit = 0f;
        _currentStamina.OnValueChanged -= OnCurrentStaminaChanged;
        _staminaState.OnValueChanged -= OnStaminaStateChangedInternal;

        if (_instance == this)
        {
            Instance = null;
        }
    }

    private void OnCurrentStaminaChanged(float previous, float current)
    {
        RaiseStaminaChanged(current);
    }

    private void OnStaminaStateChangedInternal(StaminaState previous, StaminaState current)
    {
        RaiseStateChanged(current);

        if (current == StaminaState.PassOut && previous != StaminaState.PassOut && (!IsNetworked || IsOwner))
        {
            if (ScreenFader.Instance != null)
            {
                ScreenFader.Instance.TriggerPassOutSleep();
            }
        }
    }

    private void RaiseStaminaChanged(float current)
    {
        float max = MaxStamina;
        OnStaminaChanged?.Invoke(current, max);
        onStaminaChanged?.Invoke(current, max); // Legacy
    }

    private void RaiseStateChanged(StaminaState current)
    {
        OnStaminaStateChanged?.Invoke(current);
        onStateStaminaChanged?.Invoke(current); // Legacy
    }

    // ==================== PUBLIC API ====================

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

    /// <summary>
    /// Called by owner to consume stamina. Cost multiplier is resolved on the owner, ServerRpc applies it.
    /// </summary>
    public void ConsumeStamina(float amount)
    {
        if (!enableStaminaConsumption || amount <= 0f) return;
        if (IsNetworked && !IsOwner) return;
        if (_staminaState.Value == StaminaState.PassOut) return;

        // Check if player is sleeping (via PlayerMovement bridge)
        var localMovement = PlayerNetworkAvatar.GetLocalPlayerMovement();
        if (localMovement == null) localMovement = PlayerMovement.instance;
        if (localMovement != null && localMovement.isSleeping) return;

        ResolveCharacterStats();
        float costMult = characterStats != null
            ? Mathf.Max(0.25f, characterStats.GetValue(StatType.StaminaCostMultiplier))
            : 1f;
        float finalCost = amount * costMult;

        if (IsNetworked)
        {
            // ServerRpc performs the authoritative mutation for both remote clients and host.
            ConsumeStaminaServerRpc(finalCost);
        }
        else
        {
            ApplyStamina(Mathf.Max(_currentStamina.Value - finalCost, passOutThreshold - 10f));
        }
    }

    /// <summary>
    /// Called when player passes out or sleeps - reset stamina to full or half.
    /// </summary>
    public void ResetStamina()
    {
        if (IsNetworked && !IsOwner) return;

        float max = MaxStamina;
        float newStamina = (_staminaState.Value == StaminaState.PassOut) ? max * 0.5f : max;
        SetStaminaAuthoritative(newStamina, forceNormal: true);
    }

    /// <summary>
    /// Restores an amount of stamina (food, potions). Ignored while passed out.
    /// </summary>
    public void RestoreStamina(float amount)
    {
        if (amount <= 0f || _staminaState.Value == StaminaState.PassOut) return;
        if (IsNetworked && !IsOwner) return;

        SetStaminaAuthoritative(Mathf.Min(MaxStamina, _currentStamina.Value + amount), forceNormal: false);
    }

    /// <summary>
    /// Restores the current stamina value from save data, clamped to the stat-driven max.
    /// </summary>
    public void RestoreCurrentStamina(float savedCurrent)
    {
        if (IsNetworked && !IsOwner) return;

        ResolveCharacterStats();
        SetStaminaAuthoritative(Mathf.Clamp(savedCurrent, 0f, MaxStamina), forceNormal: false);
    }

    /// <summary>
    /// Load stamina from legacy save data (owner only). With CharacterStats bound, the computed max is kept.
    /// </summary>
    public void LoadStamina(float current, float legacyMax)
    {
        if (IsNetworked && !IsOwner) return;

        ResolveCharacterStats();
        if (characterStats == null && legacyMax > 0f)
        {
            maxStamina = legacyMax;
        }

        RestoreCurrentStamina(current);
    }

    public void NotifyCurrentStamina()
    {
        RaiseStaminaChanged(_currentStamina.Value);
    }

    /// <summary>
    /// Legacy bridge for code using PlayerStamina.Instance
    /// Returns the LOCAL player's stamina component.
    /// </summary>
    public static PlayerStamina GetLocalPlayerStamina()
    {
        return Instance;
    }

    // ==================== INTERNAL STATE ====================

    private void SetStaminaAuthoritative(float value, bool forceNormal)
    {
        if (IsNetworked)
        {
            SetStaminaServerRpc(value, forceNormal);
        }
        else
        {
            ApplyStamina(value, forceNormal);
        }
    }

    /// <summary>
    /// Writes stamina + state. Runs on the server when networked, or locally when offline.
    /// When offline, NetworkVariable callbacks are not raised, so events are fired manually.
    /// </summary>
    private void ApplyStamina(float value, bool forceNormal = false)
    {
        bool networked = IsNetworked;
        float previous = _currentStamina.Value;
        StaminaState previousState = _staminaState.Value;

        _currentStamina.Value = value;
        _staminaState.Value = forceNormal ? StaminaState.Normal : EvaluateState(value);

        if (!networked)
        {
            if (!Mathf.Approximately(previous, value)) RaiseStaminaChanged(value);
            else NotifyCurrentStamina();
            if (previousState != _staminaState.Value) OnStaminaStateChangedInternal(previousState, _staminaState.Value);
        }
    }

    private StaminaState EvaluateState(float stamina)
    {
        if (stamina <= passOutThreshold) return StaminaState.PassOut;
        if (stamina <= exhaustedThreshold) return StaminaState.Exhausted;
        return StaminaState.Normal;
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = true)]
    private void ConsumeStaminaServerRpc(float amount, ServerRpcParams rpcParams = default)
    {
        if (amount <= 0f) return;

        // Server authoritative validation; clamp to prevent underflow
        ApplyStamina(Mathf.Max(_currentStamina.Value - amount, passOutThreshold - 10f));
    }

    [ServerRpc(RequireOwnership = true)]
    private void SetStaminaServerRpc(float value, bool forceNormal, ServerRpcParams rpcParams = default)
    {
        ApplyStamina(Mathf.Clamp(value, passOutThreshold - 10f, MaxStamina), forceNormal);
    }

    // ==================== CHARACTER STATS ====================

    private void ResolveCharacterStats()
    {
        if (characterStats == null)
        {
            characterStats = GetComponent<CharacterStats>();
        }
        // Only fall back to the global singleton for the local / offline player, never for a remote avatar.
        if (characterStats == null && (!IsSpawned || IsOwner))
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
        float effectiveMax = MaxStamina;
        if (_currentStamina.Value > effectiveMax && (!IsNetworked || IsServer))
        {
            ApplyStamina(effectiveMax);
            return;
        }

        if (emitEvent)
        {
            RaiseStaminaChanged(_currentStamina.Value);
        }
    }
}
