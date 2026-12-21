using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum ChestTransferMode : byte { Slot, Half, One, Quick, All }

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
    private bool _breaking;

    public bool IsOpen => _isOpen.Value;
    public ulong CurrentUserClientId => _currentUserClientId.Value;

    private Inventory ChestInventory => _chest != null ? _chest.Inventory : null;
    private bool IsPlacedChest => _chest != null && _chest.IsPlacedChest;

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
        if (IsPlacedChest && !_chest.IsRetired) ChestUI.Instance?.CloseRemovedChest(_chest);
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

        if (_breaking || (_isOpen.Value && _currentUserClientId.Value != senderClientId))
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
        if (IsPlacedChest || !_isOpen.Value || _currentUserClientId.Value != senderClientId)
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

    public static bool RoutePlacedChestTransfer(Inventory from, int fromIndex, Inventory to, int toIndex, ChestTransferMode mode)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) return false;
        var bridge = from.GetComponent<ChestNetworkBehaviour>() ?? to.GetComponent<ChestNetworkBehaviour>();
        if (bridge == null || !bridge.IsPlacedChest) return false;

        Inventory bag = PlayerNetworkAvatar.GetLocalPlayerInventory();
        if (bridge.IsSpawned && bridge.IsOpen && bridge.CurrentUserClientId == NetworkManager.Singleton.LocalClientId &&
            (from == bridge.ChestInventory || from == bag) && (to == bridge.ChestInventory || to == bag))
        {
            bridge.TransferPlacedChestServerRpc(from == bridge.ChestInventory, fromIndex,
                to == bridge.ChestInventory, toIndex, mode);
        }
        return true;
    }

    [ServerRpc(RequireOwnership = false)]
    private void TransferPlacedChestServerRpc(bool fromChest, int fromIndex, bool toChest, int toIndex,
        ChestTransferMode mode, ServerRpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!IsPlacedChest || _breaking || !_isOpen.Value || _currentUserClientId.Value != sender ||
            (!fromChest && !toChest) || !NetworkManager.ConnectedClients.TryGetValue(sender, out var client) ||
            client.PlayerObject == null || !_chest.CanInteract(client.PlayerObject.gameObject)) return;

        var bag = client.PlayerObject.GetComponent<InventoryNetworkBridge>();
        if (bag == null) return;
        var from = fromChest ? _syncedSlots : bag.Slots;
        var to = toChest ? _syncedSlots : bag.Slots;
        if (mode == ChestTransferMode.All || mode == ChestTransferMode.Quick)
        {
            if (from == to) return;
            if (mode == ChestTransferMode.All)
            {
                for (int i = 0; i < from.Count; i++) TransferToInventory(from, i, to);
            }
            else if (fromIndex >= 0 && fromIndex < from.Count)
                TransferToInventory(from, fromIndex, to);
        }
        else if (fromIndex >= 0 && fromIndex < from.Count && toIndex >= 0 && toIndex < to.Count &&
            (from != to || fromIndex != toIndex))
        {
            TransferSlot(from, fromIndex, to, toIndex, mode);
        }
    }

    private static void TransferToInventory(NetworkList<NetworkInventorySlotData> from, int index,
        NetworkList<NetworkInventorySlotData> to)
    {
        var source = from[index];
        if (source.IsEmpty) return;
        for (int i = 0; i < to.Count && !from[index].IsEmpty; i++)
        {
            if (SameStack(source, to[i])) TransferSlot(from, index, to, i, ChestTransferMode.Quick);
        }
        for (int i = 0; i < to.Count && !from[index].IsEmpty; i++)
        {
            if (to[i].IsEmpty) TransferSlot(from, index, to, i, ChestTransferMode.Quick);
        }
    }

    private static bool SameStack(NetworkInventorySlotData a, NetworkInventorySlotData b)
    {
        return !b.IsEmpty && a.itemId == b.itemId && a.quality == b.quality;
    }

    private static void TransferSlot(NetworkList<NetworkInventorySlotData> from, int fromIndex,
        NetworkList<NetworkInventorySlotData> to, int toIndex, ChestTransferMode mode)
    {
        var source = from[fromIndex];
        if (source.IsEmpty) return;
        ItemData item = ItemDatabase.Instance?.GetItemById(source.itemId.ToString());
        if (item == null) return;

        var target = to[toIndex];
        int room = target.IsEmpty ? item.MaxStack : SameStack(source, target) ? item.MaxStack - target.count : 0;
        if (room <= 0)
        {
            if (mode != ChestTransferMode.Slot) return;
            from[fromIndex] = target;
            to[toIndex] = source;
            return;
        }

        int requested = mode switch
        {
            ChestTransferMode.One => 1,
            ChestTransferMode.Half => Mathf.Max(1, source.count / 2),
            _ => source.count
        };
        int moved = Mathf.Min(requested, room);
        int remaining = source.count - moved;
        from[fromIndex] = remaining > 0 ? new NetworkInventorySlotData(source.itemId, remaining, source.quality) : default;
        to[toIndex] = new NetworkInventorySlotData(source.itemId, (target.IsEmpty ? 0 : target.count) + moved, source.quality);
    }

    public bool TryBeginBreak(List<NetworkInventorySlotData> contents)
    {
        if (!IsServer || !IsSpawned || _breaking) return false;
        _breaking = true;
        for (int i = 0; i < _syncedSlots.Count; i++)
        {
            if (!_syncedSlots[i].IsEmpty) contents.Add(_syncedSlots[i]);
        }
        return true;
    }

    public void CancelBreak()
    {
        _breaking = false;
    }

    public NetworkInventorySlotData GetSlotData(int index) => _syncedSlots[index];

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

        if (_chest != null && !_chest.IsRetired && (!IsPlacedChest || _pendingInteractor != null))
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
        if (IsPlacedChest || _isApplyingNetworkSync || !IsSpawned) return;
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
        if (!IsPlacedChest && NetworkManager.Singleton != null && _isOpen.Value && _currentUserClientId.Value == NetworkManager.Singleton.LocalClientId)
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
            if (IsPlacedChest) ChestStorage.ApplyPlacedSlotMetadata(_chest, _syncedSlots);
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
