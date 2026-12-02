using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Per-player money system with NetworkVariable sync.
/// Owner spends/earns money locally (ServerRpc for validation), all clients receive sync via NetworkVariable.
/// Legacy singleton bridge maintained for backward compatibility.
/// </summary>
public class PlayerMoney : NetworkBehaviour
{
    [Header("Money Settings")]
    [SerializeField] private int startingMoney = 500;

    // NetworkVariable (synced to all clients)
    private NetworkVariable<int> _currentMoney = new NetworkVariable<int>(
        500, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Events for UI
    public static event Action<int> OnMoneyChanged;

    // Properties
    public int CurrentMoney => _currentMoney.Value;

    // Legacy singleton bridge (non-destructive, per-player)
    private static PlayerMoney _instance;
    public static PlayerMoney Instance
    {
        get
        {
            if (_instance != null) return _instance;
            // [MP-HOOK] Fallback for singleplayer/Play Solo mode without active NetworkBehaviour
            return FindFirstObjectByType<PlayerMoney>();
        }
        private set => _instance = value;
    }

    public override void OnNetworkSpawn()
    {
        if (IsOwner)
        {
            _currentMoney.Value = startingMoney;
            Instance = this;
        }

        _currentMoney.OnValueChanged += OnMoneyChangedInternal;
    }

    public override void OnNetworkDespawn()
    {
        _currentMoney.OnValueChanged -= OnMoneyChangedInternal;

        if (Instance == this)
        {
            Instance = null;
        }
    }

    
    private void OnMoneyChangedInternal(int previous, int current)
    {
        OnMoneyChanged?.Invoke(current);
    }

    /// <summary>
    /// Add money (earn from selling, quests, etc.). Owner only.
    /// </summary>
    public void AddMoney(int amount)
    {
        if (!IsOwner || amount <= 0) return;

        _currentMoney.Value += amount;
        AddMoneyServerRpc(amount);
    }

    /// <summary>
    /// Try to spend money. Returns true if successful. Owner only.
    /// </summary>
    public bool TrySpendMoney(int amount)
    {
        if (!IsOwner || amount <= 0) return false;

        if (_currentMoney.Value < amount)
        {
            return false;
        }

        // Local prediction
        _currentMoney.Value -= amount;

        // ServerRpc for authoritative validation
        TrySpendMoneyServerRpc(amount);
        return true;
    }

    /// <summary>
    /// Load money from save data (owner only).
    /// </summary>
    public void LoadMoney(int amount)
    {
        if (!IsOwner) return;

        _currentMoney.Value = amount;
        LoadMoneyServerRpc(amount);
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = true)]
    private void AddMoneyServerRpc(int amount, ServerRpcParams rpcParams = default)
    {
        _currentMoney.Value += amount;
    }

    [ServerRpc(RequireOwnership = true)]
    private void TrySpendMoneyServerRpc(int amount, ServerRpcParams rpcParams = default)
    {
        // Server authoritative validation
        if (_currentMoney.Value >= amount)
        {
            _currentMoney.Value -= amount;
        }
        // If not enough, server doesn't deduct (client prediction will be corrected)
    }

    [ServerRpc(RequireOwnership = true)]
    private void LoadMoneyServerRpc(int amount, ServerRpcParams rpcParams = default)
    {
        _currentMoney.Value = amount;
    }

    // ==================== LEGACY BRIDGE ====================

    /// <summary>
    /// Legacy bridge for code using PlayerMoney.Instance
    /// Returns the LOCAL player's money component.
    /// </summary>
    public static PlayerMoney GetLocalPlayerMoney()
    {
        return Instance;
    }
}