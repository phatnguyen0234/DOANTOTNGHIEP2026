using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-authoritative registry mapping client IDs to player avatars and spawn slots (0..3).
/// Maintains fixed 4-player slot assignment for persistent player identity across sessions.
/// </summary>
public class NetworkPlayerRegistry : NetworkBehaviour
{
    public const int MaxPlayers = 4;
    private const ulong NoUserClientId = ulong.MaxValue;

    [Header("Spawn Points")]
    [Tooltip("Fixed spawn positions for player slots 0, 1, 2, 3 (Host, Client1, Client2, Client3).")]
    [SerializeField] private Transform[] spawnPoints = new Transform[MaxPlayers];

    // Server state: clientId -> assigned slot index (0..3)
    private readonly Dictionary<ulong, int> _clientToSlot = new Dictionary<ulong, int>();
    // Server state: slot index -> NetworkObjectId of spawned avatar
    private readonly int[] _slotToNetworkObjectId = new int[MaxPlayers];
    // Server state: slot index -> clientId (for quick reverse lookup)
    private readonly ulong[] _slotToClientId = new ulong[MaxPlayers];

    // Events
    public static event Action<ulong, int> OnPlayerAssignedSlot;      // clientId, slotIndex
    public static event Action<ulong> OnPlayerUnregistered;           // clientId

    public static NetworkPlayerRegistry Instance { get; private set; }

    public override void OnNetworkSpawn()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        for (int i = 0; i < _slotToClientId.Length; i++)
        {
            _slotToClientId[i] = NoUserClientId;
        }

        if (IsServer)
        {
            NetworkSessionService.OnLocalClientConnected += HandleLocalClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnected;
        }
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer)
        {
            NetworkSessionService.OnLocalClientConnected -= HandleLocalClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnected;
        }

        if (Instance == this) Instance = null;
    }

    private void HandleLocalClientConnected(ulong clientId)
    {
        if (!IsServer) return;

        // Host gets slot 0, others get next available
        int assignedSlot = AssignSlot(clientId);
        if (assignedSlot >= 0)
        {
            SpawnPlayerAvatar(clientId, assignedSlot);
        }
    }

    private void HandleClientDisconnected(ulong clientId)
    {
        if (!IsServer) return;

        if (_clientToSlot.TryGetValue(clientId, out int slot))
        {
            FreeSlot(slot, clientId);
        }
    }

    /// <summary>
    /// Assign the next available slot to a client. Returns -1 if full.
    /// Host (first connection) always gets slot 0.
    /// </summary>
    private int AssignSlot(ulong clientId)
    {
        // Find first free slot
        for (int i = 0; i < MaxPlayers; i++)
        {
            if (_slotToClientId[i] == NoUserClientId)
            {
                _slotToClientId[i] = clientId;
                _clientToSlot[clientId] = i;
                _slotToNetworkObjectId[i] = 0;
                OnPlayerAssignedSlot?.Invoke(clientId, i);
                Debug.Log($"[PlayerRegistry] Client {clientId} assigned to slot {i}");
                return i;
            }
        }
        return -1; // Server full
    }

    private void FreeSlot(int slot, ulong clientId)
    {
        if (slot < 0 || slot >= MaxPlayers) return;
        if (_slotToClientId[slot] != clientId) return;

        _slotToClientId[slot] = NoUserClientId;
        _clientToSlot.Remove(clientId);
        _slotToNetworkObjectId[slot] = 0;

        OnPlayerUnregistered?.Invoke(clientId);
        Debug.Log($"[PlayerRegistry] Client {clientId} freed slot {slot}");
    }

    /// <summary>
    /// Server spawns the PlayerNetworkAvatar for a client at their assigned slot.
    /// </summary>
    private void SpawnPlayerAvatar(ulong clientId, int slot)
    {
        if (slot < 0 || slot >= MaxPlayers) return;

        var avatarPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
        if (avatarPrefab == null)
        {
            Debug.LogError("[PlayerRegistry] No Player Prefab assigned in NetworkManager!");
            return;
        }

        Vector3 spawnPos = (slot < spawnPoints.Length && spawnPoints[slot] != null)
            ? spawnPoints[slot].position
            : Vector3.zero;

        var avatarObj = Instantiate(avatarPrefab, spawnPos, Quaternion.identity);
        var avatarNetworkObj = avatarObj.GetComponent<NetworkObject>();

        if (avatarNetworkObj == null)
        {
            Debug.LogError("[PlayerRegistry] Player prefab missing NetworkObject component!");
            Destroy(avatarObj);
            return;
        }

        // Spawn with ownership assigned to the client
        avatarNetworkObj.SpawnAsPlayerObject(clientId, true);

        _slotToNetworkObjectId[slot] = (int)avatarNetworkObj.NetworkObjectId;

        Debug.Log($"[PlayerRegistry] Spawned avatar for client {clientId} at slot {slot} (NetworkObjectId: {avatarNetworkObj.NetworkObjectId})");
    }

    // ==================== PUBLIC QUERY API (Server) ====================

    /// <summary>Get the slot index assigned to a client (0..3), or -1 if not assigned.</summary>
    public int GetSlotForClient(ulong clientId)
    {
        return _clientToSlot.TryGetValue(clientId, out int slot) ? slot : -1;
    }

    /// <summary>Get the client ID occupying a slot, or 0 if empty.</summary>
    public ulong GetClientAtSlot(int slot)
    {
        if (slot < 0 || slot >= MaxPlayers) return 0;
        return _slotToClientId[slot] == NoUserClientId ? 0 : _slotToClientId[slot];
    }

    /// <summary>Get the NetworkObjectId of the avatar at a slot, or 0 if none.</summary>
    public ulong GetAvatarNetworkObjectIdAtSlot(int slot)
    {
        if (slot < 0 || slot >= MaxPlayers) return 0;
        return (ulong)_slotToNetworkObjectId[slot];
    }

    /// <summary>Get the PlayerNetworkAvatar component for a client (Server only).</summary>
    public PlayerNetworkAvatar GetAvatarForClient(ulong clientId)
    {
        int slot = GetSlotForClient(clientId);
        if (slot < 0) return null;

        ulong netObjId = GetAvatarNetworkObjectIdAtSlot(slot);
        if (netObjId == 0) return null;

        if (NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(netObjId, out var netObj))
        {
            return netObj.GetComponent<PlayerNetworkAvatar>();
        }
        return null;
    }

    /// <summary>Get all currently connected client IDs.</summary>
    public IReadOnlyList<ulong> GetConnectedClients()
    {
        return new List<ulong>(_clientToSlot.Keys);
    }

    /// <summary>Check if a slot is occupied.</summary>
    public bool IsSlotOccupied(int slot)
    {
        return slot >= 0 && slot < MaxPlayers && _slotToClientId[slot] != NoUserClientId;
    }

    // ==================== CLIENT QUERY API (All) ====================

    /// <summary>Local client's assigned slot (valid after connection approval).</summary>
    public int LocalClientSlot => IsServer
        ? GetSlotForClient(NetworkManager.Singleton.LocalClientId)
        : _localClientSlotCache;

    private int _localClientSlotCache = -1;

    /// <summary>ClientRpc to inform clients of their assigned slot.</summary>
    [ClientRpc]
    public void NotifySlotAssignmentClientRpc(ulong clientId, int slot, ClientRpcParams clientRpcParams = default)
    {
        if (clientId == NetworkManager.Singleton.LocalClientId)
        {
            _localClientSlotCache = slot;
            Debug.Log($"[PlayerRegistry] Local client assigned to slot {slot}");
        }
    }
}