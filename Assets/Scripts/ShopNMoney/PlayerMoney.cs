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
        500, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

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
            if (_instance != null && _instance.gameObject.activeInHierarchy) return _instance;
            // [MP-HOOK] Fallback only in offline singleplayer; in multiplayer wait for local IsOwner spawn
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
            {
                return FindFirstObjectByType<PlayerMoney>();
            }
            return null;
        }
        private set => _instance = value;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            _currentMoney.Value = startingMoney;
        }

        if (IsOwner)
        {
            Instance = this;
        }

        _currentMoney.OnValueChanged += OnMoneyChangedInternal;

        // [MP-HOOK] Notify already-mounted UI of initial owner balance on spawn
        if (IsOwner)
        {
            OnMoneyChanged?.Invoke(_currentMoney.Value);
        }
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
        // [MP-HOOK] Only broadcast UI updates for the local owner (or offline singleplayer)
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !IsOwner)
        {
            return;
        }
        OnMoneyChanged?.Invoke(current);
    }

    /// <summary>
    /// Add money (earn from selling, quests, etc.). Owner only.
    /// </summary>
    public void AddMoney(int amount)
    {
        if (amount <= 0) return;

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            _currentMoney.Value += amount;
            return;
        }

        if (!IsOwner) return;
        AddMoneyServerRpc(amount);
    }

    /// <summary>
    /// Try to spend money. Returns true if successful. Owner/offline only;
    /// in multiplayer, non-server clients must use a server-authoritative transaction RPC.
    /// </summary>
    public bool TrySpendMoney(int amount)
    {
        if (amount <= 0) return false;

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            if (_currentMoney.Value < amount) return false;
            _currentMoney.Value -= amount;
            return true;
        }

        if (!IsOwner) return false;

        if (IsServer)
        {
            return TrySpendMoneyOnServer(amount);
        }

        Debug.LogWarning("[PlayerMoney] Client TrySpendMoney cannot confirm spend synchronously; use a server-authoritative RPC.");
        return false;
    }

    /// <summary>
    /// Load money from save data (owner only).
    /// </summary>
    public void LoadMoney(int amount)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            _currentMoney.Value = amount;
            return;
        }

        if (!IsOwner) return;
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

    /// <summary>
    /// Adds money directly when invoked by a server-authoritative system.
    /// </summary>
    public void AddMoneyOnServer(int amount)
    {
        if (!IsServer || amount <= 0) return;
        _currentMoney.Value += amount;
    }

    /// <summary>
    /// Deducts money directly when invoked by a server-authoritative system.
    /// </summary>
    public bool TrySpendMoneyOnServer(int amount)
    {
        if (!IsServer || amount <= 0) return false;
        if (_currentMoney.Value < amount) return false;
        _currentMoney.Value -= amount;
        return true;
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