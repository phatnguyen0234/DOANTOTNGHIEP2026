using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Per-player stamina system with NetworkVariable sync.
/// Owner consumes stamina locally (ServerRpc for validation), all clients receive sync via NetworkVariable.
/// Legacy singleton bridge maintained for backward compatibility.
/// </summary>
public class PlayerStamina : NetworkBehaviour
{
    public enum StaminaState
    {
        Normal,
        Exhausted,
        PassOut
    }

    [Header("Stamina Settings")]
    [SerializeField] private float maxStamina = 270f;
    [SerializeField] private float passOutThreshold = -15f;
    [SerializeField] private float exhaustedThreshold = 0f;

    // NetworkVariables (synced to all clients)
    private NetworkVariable<float> _currentStamina = new NetworkVariable<float>(
        270f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private NetworkVariable<StaminaState> _staminaState = new NetworkVariable<StaminaState>(
        StaminaState.Normal, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Events for UI (owner only fires locally, but all clients can subscribe)
    public static event Action<float, float> onStaminaChanged;      // current, max (legacy name)
    public static event Action<StaminaState> onStateStaminaChanged; // legacy name
    public static event Action<float, float> OnStaminaChanged;      // current, max (new name)
    public static event Action<StaminaState> OnStaminaStateChanged; // new name

    // Properties
    public float MaxStamina => maxStamina;
    public float CurrentStamina => _currentStamina.Value;

    // Legacy property aliases for backward compatibility
    public float Max => maxStamina;           // Legacy alias for MaxStamina (SaveManager, StaminaUI)
    public float Current => _currentStamina.Value; // Legacy alias for CurrentStamina

    public StaminaState State => _staminaState.Value;
    public bool IsExhausted => _staminaState.Value == StaminaState.Exhausted;
    public bool IsPassedOut => _staminaState.Value == StaminaState.PassOut;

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

    public override void OnNetworkSpawn()
    {
        if (IsOwner)
        {
            // Initialize owner values
            _currentStamina.Value = maxStamina;
            _staminaState.Value = StaminaState.Normal;
            Instance = this;
        }

        // Subscribe to NetworkVariable changes
        _currentStamina.OnValueChanged += OnCurrentStaminaChanged;
        _staminaState.OnValueChanged += OnStaminaStateChangedInternal;
    }

    public override void OnNetworkDespawn()
    {
        _currentStamina.OnValueChanged -= OnCurrentStaminaChanged;
        _staminaState.OnValueChanged -= OnStaminaStateChangedInternal;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    
    private void OnCurrentStaminaChanged(float previous, float current)
    {
        OnStaminaChanged?.Invoke(current, maxStamina);
        onStaminaChanged?.Invoke(current, maxStamina); // Legacy
    }

    private void OnStaminaStateChangedInternal(StaminaState previous, StaminaState current)
    {
        OnStaminaStateChanged?.Invoke(current);
        onStateStaminaChanged?.Invoke(current); // Legacy
    }

    /// <summary>
    /// Called by owner to consume stamina. Runs locally immediately, ServerRpc validates.
    /// </summary>
    public void ConsumeStamina(float amount)
    {
        if (!IsOwner) return;
        if (_staminaState.Value == StaminaState.PassOut) return;

        // Check if player is sleeping (via PlayerMovement bridge)
        var localMovement = PlayerNetworkAvatar.GetLocalPlayerMovement();
        if (localMovement != null && localMovement.isSleeping) return;

        // Local prediction
        float newStamina = _currentStamina.Value - amount;
        _currentStamina.Value = newStamina;

        // Update state locally
        UpdateStateFromStamina(newStamina);

        // ServerRpc for authoritative validation
        ConsumeStaminaServerRpc(amount);
    }

    private void UpdateStateFromStamina(float stamina)
    {
        if (stamina <= passOutThreshold)
        {
            _staminaState.Value = StaminaState.PassOut;
        }
        else if (stamina <= exhaustedThreshold)
        {
            _staminaState.Value = StaminaState.Exhausted;
        }
        else
        {
            _staminaState.Value = StaminaState.Normal;
        }
    }

    /// <summary>
    /// Called when player passes out or sleeps - reset stamina to full or half.
    /// </summary>
    public void ResetStamina()
    {
        if (!IsOwner) return;

        float newStamina = (_staminaState.Value == StaminaState.PassOut)
            ? maxStamina * 0.5f
            : maxStamina;

        _currentStamina.Value = newStamina;
        _staminaState.Value = StaminaState.Normal;

        ResetStaminaServerRpc(newStamina);
    }

    /// <summary>
    /// Load stamina from save data (owner only).
    /// </summary>
    public void LoadStamina(float current, float max)
    {
        if (!IsOwner) return;

        maxStamina = max;
        _currentStamina.Value = current;
        UpdateStateFromStamina(current);

        LoadStaminaServerRpc(current, max);
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = true)]
    private void ConsumeStaminaServerRpc(float amount, ServerRpcParams rpcParams = default)
    {
        // Server authoritative validation
        float validatedStamina = _currentStamina.Value - amount;
        _currentStamina.Value = Mathf.Max(validatedStamina, passOutThreshold - 10f); // Clamp to prevent underflow
        UpdateStateFromStamina(_currentStamina.Value);
    }

    [ServerRpc(RequireOwnership = true)]
    private void ResetStaminaServerRpc(float newStamina, ServerRpcParams rpcParams = default)
    {
        _currentStamina.Value = newStamina;
        _staminaState.Value = StaminaState.Normal;
    }

    [ServerRpc(RequireOwnership = true)]
    private void LoadStaminaServerRpc(float current, float max, ServerRpcParams rpcParams = default)
    {
        maxStamina = max;
        _currentStamina.Value = current;
        UpdateStateFromStamina(current);
    }

    // ==================== LEGACY BRIDGE ====================

    /// <summary>
    /// Legacy bridge for code using PlayerStamina.Instance
    /// Returns the LOCAL player's stamina component.
    /// </summary>
    public static PlayerStamina GetLocalPlayerStamina()
    {
        return Instance;
    }
}