using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-authoritative network bridge for world Chests with anti-race lock.
/// Prevents simultaneous access by multiple clients and syncs chest slots via NetworkList.
/// </summary>
[RequireComponent(typeof(Chest))]
public class ChestNetworkBehaviour : NetworkBehaviour
{
    private const ulong NoUserClientId = ulong.MaxValue;

    [Header("References")]
    [Tooltip("Reference to the Chest component on this GameObject (auto-resolved if empty).")]
    [SerializeField] private Chest _chest;

    private readonly NetworkVariable<bool> _isOpen = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<ulong> _currentUserClientId = new NetworkVariable<ulong>(
        NoUserClientId, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private NetworkList<NetworkInventorySlotData> _syncedSlots;

    private bool _isApplyingNetworkSync = false;
    private GameObject _pendingInteractor;

    public bool IsOpen => _isOpen.Value;
    public ulong CurrentUserClientId => _currentUserClientId.Value;

    private Inventory ChestInventory => _chest != null ? _chest.Inventory : null;

    private void Awake()
    {
        if (_chest == null)
        {
            _chest = GetComponent<Chest>();
        }

        _syncedSlots = new NetworkList<NetworkInventorySlotData>();
    }

    public override void OnNetworkSpawn()
    {
        if (_chest == null)
        {
            _chest = GetComponent<Chest>();
        }

        _syncedSlots.OnListChanged += OnSyncedSlotsChanged;
        _isOpen.OnValueChanged += OnIsOpenChanged;

        if (IsServer)
        {
            InitializeServerSlotsFromChest();
            if (NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
        }
        else
        {
            ApplyNetworkSlotsToLocalInventory();
        }

        if (ChestInventory != null)
        {
            ChestInventory.OnInventoryChanged -= OnLocalChestInventoryChanged;
            ChestInventory.OnInventoryChanged += OnLocalChestInventoryChanged;
        }
    }

    public override void OnNetworkDespawn()
    {
        _syncedSlots.OnListChanged -= OnSyncedSlotsChanged;
        _isOpen.OnValueChanged -= OnIsOpenChanged;

        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        if (ChestInventory != null)
        {
            ChestInventory.OnInventoryChanged -= OnLocalChestInventoryChanged;
        }

        _pendingInteractor = null;
    }

    /// <summary>
    /// Requests to open the chest on the server. Enforces single-user anti-race lock.
    /// </summary>
    public void RequestOpen(GameObject interactor)
    {
        if (!IsSpawned) return;
        _pendingInteractor = interactor;
        RequestOpenServerRpc();
    }

    /// <summary>
    /// Notifies the server that the local user closed the chest UI.
    /// </summary>
    public void NotifyClosed()
    {
        if (!IsSpawned) return;
        _pendingInteractor = null;
        CloseChestServerRpc();
    }

    [ServerRpc(RequireOwnership = false)]
    public void RequestOpenServerRpc(ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;

        if (_isOpen.Value && _currentUserClientId.Value != senderClientId)
        {
            SendOpenResultToClient(senderClientId, false);
            return;
        }

        _isOpen.Value = true;
        _currentUserClientId.Value = senderClientId;
        SendOpenResultToClient(senderClientId, true);
    }

    [ServerRpc(RequireOwnership = false)]
    public void SyncChestSlotsServerRpc(NetworkInventorySlotData[] updatedSlots, ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (!_isOpen.Value || _currentUserClientId.Value != senderClientId)
        {
            return;
        }

        if (updatedSlots == null) return;

        _isApplyingNetworkSync = true;
        try
        {
            if (_syncedSlots.Count != updatedSlots.Length)
            {
                _syncedSlots.Clear();
                for (int i = 0; i < updatedSlots.Length; i++)
                {
                    _syncedSlots.Add(updatedSlots[i]);
                }
            }
            else
            {
                for (int i = 0; i < updatedSlots.Length; i++)
                {
                    _syncedSlots[i] = updatedSlots[i];
                }
            }

            if (senderClientId != NetworkManager.ServerClientId)
            {
                ApplyNetworkSlotsToLocalInventory();
            }
        }
        finally
        {
            _isApplyingNetworkSync = false;
        }
    }

    [ServerRpc(RequireOwnership = false)]
    public void CloseChestServerRpc(ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (_isOpen.Value && _currentUserClientId.Value == senderClientId)
        {
            _isOpen.Value = false;
            _currentUserClientId.Value = NoUserClientId;
        }
    }

    private void SendOpenResultToClient(ulong targetClientId, bool approved)
    {
        ClientRpcParams clientRpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams
            {
                TargetClientIds = new[] { targetClientId }
            }
        };
        OpenResultClientRpc(approved, clientRpcParams);
    }

    [ClientRpc]
    private void OpenResultClientRpc(bool approved, ClientRpcParams clientRpcParams = default)
    {
        if (!approved)
        {
            _pendingInteractor = null;
            Debug.Log("[ChestNetworkBehaviour] Chest is currently in use by another player.");
            return;
        }

        if (_chest != null)
        {
            GameObject interactor = _pendingInteractor != null
                ? _pendingInteractor
                : (PlayerMovement.instance != null ? PlayerMovement.instance.gameObject : null);
            _pendingInteractor = null;
            _chest.OpenChestFromNetwork(interactor);
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (!IsServer) return;

        if (_isOpen.Value && _currentUserClientId.Value == clientId)
        {
            _isOpen.Value = false;
            _currentUserClientId.Value = NoUserClientId;
        }
    }

    private void OnIsOpenChanged(bool previous, bool current)
    {
        if (_chest != null)
        {
            _chest.ApplyNetworkVisual(current);
        }
    }

    private void OnLocalChestInventoryChanged()
    {
        if (_isApplyingNetworkSync || !IsSpawned) return;
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) return;
        if (!_isOpen.Value || _currentUserClientId.Value != NetworkManager.Singleton.LocalClientId) return;

        Inventory inv = ChestInventory;
        if (inv == null) return;

        NetworkInventorySlotData[] payload = new NetworkInventorySlotData[inv.Capacity];
        for (int i = 0; i < inv.Capacity; i++)
        {
            InventorySlot slot = inv.GetSlot(i);
            if (slot != null && !slot.IsEmpty() && slot.ItemData != null)
            {
                payload[i] = new NetworkInventorySlotData(slot.ItemData.ItemID, slot.Amount);
            }
            else
            {
                payload[i] = new NetworkInventorySlotData();
            }
        }

        SyncChestSlotsServerRpc(payload);
    }

    private void OnSyncedSlotsChanged(NetworkListEvent<NetworkInventorySlotData> changeEvent)
    {
        if (_isApplyingNetworkSync) return;
        if (NetworkManager.Singleton != null && _isOpen.Value && _currentUserClientId.Value == NetworkManager.Singleton.LocalClientId)
        {
            return;
        }

        ApplyNetworkSlotsToLocalInventory();
    }

    private void InitializeServerSlotsFromChest()
    {
        Inventory inv = ChestInventory;
        if (inv == null) return;

        _isApplyingNetworkSync = true;
        try
        {
            _syncedSlots.Clear();
            for (int i = 0; i < inv.Capacity; i++)
            {
                InventorySlot slot = inv.GetSlot(i);
                if (slot != null && !slot.IsEmpty() && slot.ItemData != null)
                {
                    _syncedSlots.Add(new NetworkInventorySlotData(slot.ItemData.ItemID, slot.Amount));
                }
                else
                {
                    _syncedSlots.Add(new NetworkInventorySlotData());
                }
            }
        }
        finally
        {
            _isApplyingNetworkSync = false;
        }
    }

    private void ApplyNetworkSlotsToLocalInventory()
    {
        Inventory inv = ChestInventory;
        if (inv == null || _syncedSlots.Count == 0) return;

        _isApplyingNetworkSync = true;
        try
        {
            int count = Mathf.Min(inv.Capacity, _syncedSlots.Count);
            for (int i = 0; i < count; i++)
            {
                NetworkInventorySlotData netSlot = _syncedSlots[i];
                InventorySlot localSlot = inv.GetSlot(i);
                if (localSlot == null) continue;

                if (netSlot.IsEmpty)
                {
                    if (!localSlot.IsEmpty())
                    {
                        localSlot.Clear();
                    }
                }
                else
                {
                    ItemData itemData = ItemDatabase.Instance != null
                        ? ItemDatabase.Instance.GetItemById(netSlot.itemId.ToString())
                        : null;
                    if (itemData != null)
                    {
                        localSlot.SetItem(itemData, netSlot.count);
                    }
                    else
                    {
                        localSlot.Clear();
                    }
                }
            }

            inv.NotifyInventoryChanged();
        }
        finally
        {
            _isApplyingNetworkSync = false;
        }
    }
}
