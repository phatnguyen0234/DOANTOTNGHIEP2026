using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public struct NetworkInventorySlotData : INetworkSerializable, IEquatable<NetworkInventorySlotData>
{
    public FixedString64Bytes itemId;
    public int count;
    public int quality;

    public NetworkInventorySlotData(string itemId, int count, int quality = 0)
    {
        this.itemId = itemId ?? "";
        this.count = count;
        this.quality = quality;
    }

    public NetworkInventorySlotData(FixedString64Bytes itemId, int count, int quality = 0)
    {
        this.itemId = itemId;
        this.count = count;
        this.quality = quality;
    }

    public bool IsEmpty => itemId.IsEmpty || count <= 0;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref itemId);
        serializer.SerializeValue(ref count);
        serializer.SerializeValue(ref quality);
    }

    public bool Equals(NetworkInventorySlotData other)
    {
        return itemId == other.itemId && count == other.count && quality == other.quality;
    }

    public override bool Equals(object obj)
    {
        return obj is NetworkInventorySlotData other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(itemId.GetHashCode(), count, quality);
    }

    public static bool operator ==(NetworkInventorySlotData left, NetworkInventorySlotData right)
    {
        return left.Equals(right);
    }

    public static bool operator !=(NetworkInventorySlotData left, NetworkInventorySlotData right)
    {
        return !left.Equals(right);
    }
}

[RequireComponent(typeof(NetworkObject))]
public class InventoryNetworkBridge : NetworkBehaviour
{
    private const int MaxSupportedCapacity = 40;

    private bool _isBound = false;
    private float _bindTimer = 0f;
    private const float BindInterval = 0.25f;

    [Header("Configuration")]
    [SerializeField, Min(1)] private int _capacity = 20;
    [SerializeField, Min(1)] private int _hotbarSize = 10;

    [Header("Component References")]
    [SerializeField] private Inventory _localInventory;
    [SerializeField] private HotbarController _hotbarController;

    private NetworkList<NetworkInventorySlotData> _slots = new NetworkList<NetworkInventorySlotData>();
    private NetworkVariable<int> _selectedHotbarSlot = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private bool _isApplyingNetworkSync = false;

    public int Capacity => _capacity;
    public int HotbarSize => _hotbarSize;
    public NetworkList<NetworkInventorySlotData> Slots => _slots;
    public int SelectedHotbarSlot => _selectedHotbarSlot.Value;
    public Inventory LocalInventory => _localInventory;
    public HotbarController HotbarController => _hotbarController;
    public bool IsLocalInventoryBound => IsSpawned && IsOwner && _isBound;

    private void Awake()
    {
        _slots.OnListChanged += OnSlotsChanged;
        _selectedHotbarSlot.OnValueChanged += OnSelectedHotbarSlotChanged;
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            ResizeServerSlots(_capacity);
        }

        if (IsOwner)
        {
            TryBindLocalSystems();
        }
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        if (!_isBound)
        {
            _bindTimer -= Time.unscaledDeltaTime;
            if (_bindTimer <= 0f)
            {
                _bindTimer = BindInterval;
                TryBindLocalSystems();
            }
        }
    }

    private void TryBindLocalSystems()
    {
        if (_isBound || !IsOwner) return;

        bool isNetListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        Inventory inventory = null;
        Inventory localPlayerInventory = PlayerNetworkAvatar.GetLocalPlayerInventory();
        if (localPlayerInventory != null && localPlayerInventory.gameObject.activeInHierarchy && localPlayerInventory.IsPlayerInventory)
        {
            inventory = localPlayerInventory;
        }
        else if (Inventory.Instance != null && Inventory.Instance.gameObject.activeInHierarchy && Inventory.Instance.IsPlayerInventory)
        {
            inventory = Inventory.Instance;
        }
        else if (!isNetListening)
        {
            inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
            if (inventory != null && !inventory.IsPlayerInventory)
            {
                inventory = null;
            }
        }

        HotbarController hotbar = _hotbarController != null
            ? _hotbarController
            : FindFirstObjectByType<HotbarController>();

        if (inventory != null && hotbar != null)
        {
            if (!SetInventoryCapacity(inventory.Capacity))
            {
                return;
            }

            _localInventory = inventory;
            _hotbarController = hotbar;
            _hotbarController.SetInventoryReference(_localInventory);

            _localInventory.OnInventoryChanged -= OnLocalInventoryChanged;
            _localInventory.OnInventoryChanged += OnLocalInventoryChanged;
            _hotbarController.OnSelectedSlotChanged -= OnLocalHotbarSlotChanged;
            _hotbarController.OnSelectedSlotChanged += OnLocalHotbarSlotChanged;

            PushFullInventoryToServer();
            PushSelectedHotbarSlotToServer();

            _isBound = true;
            Debug.Log($"[InventoryNetworkBridge] Bound to local Inventory & HotbarController for client {OwnerClientId}");
        }
    }

    public override void OnNetworkDespawn()
    {
        _slots.OnListChanged -= OnSlotsChanged;
        _selectedHotbarSlot.OnValueChanged -= OnSelectedHotbarSlotChanged;

        if (IsOwner)
        {
            if (_localInventory != null)
            {
                _localInventory.OnInventoryChanged -= OnLocalInventoryChanged;
            }
            if (_hotbarController != null)
            {
                _hotbarController.OnSelectedSlotChanged -= OnLocalHotbarSlotChanged;
            }
        }

        _isBound = false;
    }

    // ==================== NETWORK EVENT HANDLERS ====================

    private void OnSlotsChanged(NetworkListEvent<NetworkInventorySlotData> changeEvent)
    {
        if (!IsOwner || _isApplyingNetworkSync || _localInventory == null) return;

        _isApplyingNetworkSync = true;
        try
        {
            for (int i = 0; i < _capacity && i < _slots.Count; i++)
            {
                var netSlot = _slots[i];
                var localSlot = _localInventory.GetSlot(i);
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
                    ItemData itemData = ItemDatabase.Instance?.GetItemById(netSlot.itemId.ToString());
                    if (itemData != null)
                    {
                        localSlot.SetItem(itemData, netSlot.count);
                    }
                    else if (!netSlot.itemId.IsEmpty)
                    {
                        Debug.LogWarning($"[InventoryNetworkBridge] Unknown itemId '{netSlot.itemId}' at slot {i}, clearing slot.");
                        localSlot.Clear();
                    }
                }
            }

            // Refresh the UI without echoing replicated inventory back to the server.
            _localInventory.NotifyInventoryChanged();
        }
        finally
        {
            _isApplyingNetworkSync = false;
        }
    }

    private void OnSelectedHotbarSlotChanged(int previous, int current)
    {
        if (!IsOwner || _isApplyingNetworkSync || _hotbarController == null) return;

        _isApplyingNetworkSync = true;
        try
        {
            if (current >= 0 && current < _hotbarController.GetEffectiveHotbarSize())
            {
                _hotbarController.SelectSlot(current);
            }
        }
        finally
        {
            _isApplyingNetworkSync = false;
        }

        // [MP-HOOK] Notify HotbarUI and InventoryUI after applying network slot updates.
        _localInventory.NotifyInventoryChanged();
    }

    // ==================== LOCAL EVENT HANDLERS (Owner only) ====================

    private void OnLocalInventoryChanged()
    {
        if (!IsOwner || _isApplyingNetworkSync || _localInventory == null) return;
        PushFullInventoryToServer();
    }

    private void OnLocalHotbarSlotChanged(int slotIndex)
    {
        if (!IsOwner || _isApplyingNetworkSync) return;
        PushSelectedHotbarSlotToServer();
    }

    // ==================== PUSH TO SERVER (Owner -> Server) ====================

    private void PushFullInventoryToServer()
    {
        if (!IsOwner || _localInventory == null) return;

        if (IsServer)
        {
            if (_slots.Count != _capacity)
            {
                Debug.LogError($"[InventoryNetworkBridge] Server slot count {_slots.Count} != capacity {_capacity}");
                return;
            }

            // [MP-HOOK] Guard against _slots.OnListChanged firing mid-loop and clearing local slots 1..N-1.
            _isApplyingNetworkSync = true;
            try
            {
                for (int i = 0; i < _capacity; i++)
                {
                    var localSlot = _localInventory.GetSlot(i);
                    if (localSlot != null && !localSlot.IsEmpty() && localSlot.ItemData != null)
                    {
                        _slots[i] = new NetworkInventorySlotData(localSlot.ItemData.ItemID, localSlot.Amount);
                    }
                    else
                    {
                        _slots[i] = new NetworkInventorySlotData();
                    }
                }
            }
            finally
            {
                _isApplyingNetworkSync = false;
            }
        }
        else
        {
            NetworkInventorySlotData[] payload = new NetworkInventorySlotData[_capacity];
            for (int i = 0; i < _capacity; i++)
            {
                var localSlot = _localInventory.GetSlot(i);
                if (localSlot != null && !localSlot.IsEmpty() && localSlot.ItemData != null)
                {
                    payload[i] = new NetworkInventorySlotData(localSlot.ItemData.ItemID, localSlot.Amount);
                }
                else
                {
                    payload[i] = new NetworkInventorySlotData();
                }
            }
            SyncFullInventoryServerRpc(payload);
        }
    }

    private void PushSelectedHotbarSlotToServer()
    {
        if (!IsOwner || _hotbarController == null) return;
        _selectedHotbarSlot.Value = _hotbarController.SelectedSlotIndex;
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = true)]
    public void SyncFullInventoryServerRpc(NetworkInventorySlotData[] fullSlots, ServerRpcParams rpcParams = default)
    {
        if (!rpcParams.Receive.SenderClientId.Equals(OwnerClientId)) return;
        if (fullSlots == null || fullSlots.Length < 1 || fullSlots.Length > MaxSupportedCapacity) return;

        _capacity = fullSlots.Length;
        ResizeServerSlots(_capacity);

        for (int i = 0; i < _capacity; i++)
        {
            _slots[i] = fullSlots[i];
        }
    }

    [ServerRpc(RequireOwnership = true)]
    public void RequestAddItemServerRpc(FixedString64Bytes itemId, int amount, int targetSlot = -1, ServerRpcParams rpcParams = default)
    {
        if (!rpcParams.Receive.SenderClientId.Equals(OwnerClientId)) return;
        if (amount <= 0 || itemId.IsEmpty || _slots.Count != _capacity) return;

        ItemData itemData = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        if (itemData == null)
        {
            Debug.LogWarning($"[InventoryNetworkBridge] ServerRpc RequestAddItem: Unknown itemId '{itemId}'");
            return;
        }

        if (targetSlot >= _capacity) targetSlot = -1;

        bool added = false;
        if (targetSlot >= 0)
        {
            added = TryAddToSlotServer(targetSlot, itemId, amount, itemData.MaxStack);
        }
        else
        {
            for (int i = 0; i < _capacity; i++)
            {
                if (TryAddToSlotServer(i, itemId, amount, itemData.MaxStack))
                {
                    added = true;
                    break;
                }
            }
        }

        if (!added)
        {
            Debug.Log($"[InventoryNetworkBridge] Inventory full, could not add {itemId} x{amount}");
        }
    }

    [ServerRpc(RequireOwnership = true)]
    public void RequestRemoveItemServerRpc(FixedString64Bytes itemId, int amount, ServerRpcParams rpcParams = default)
    {
        if (!rpcParams.Receive.SenderClientId.Equals(OwnerClientId)) return;
        if (amount <= 0 || itemId.IsEmpty || _slots.Count != _capacity) return;

        int remaining = amount;
        for (int i = 0; i < _capacity && remaining > 0; i++)
        {
            var slot = _slots[i];
            if (!slot.IsEmpty && slot.itemId == itemId)
            {
                int canRemove = Math.Min(slot.count, remaining);
                int newCount = slot.count - canRemove;
                _slots[i] = newCount <= 0
                    ? new NetworkInventorySlotData()
                    : new NetworkInventorySlotData(slot.itemId, newCount, slot.quality);
                remaining -= canRemove;
            }
        }
    }

    [ServerRpc(RequireOwnership = true)]
    public void RequestMoveSlotServerRpc(int fromIndex, int toIndex, ServerRpcParams rpcParams = default)
    {
        if (!rpcParams.Receive.SenderClientId.Equals(OwnerClientId)) return;
        if (_slots.Count != _capacity) return;
        if (fromIndex < 0 || fromIndex >= _capacity || toIndex < 0 || toIndex >= _capacity || fromIndex == toIndex) return;

        var fromSlot = _slots[fromIndex];
        var toSlot = _slots[toIndex];

        if (fromSlot.IsEmpty) return;

        if (toSlot.IsEmpty)
        {
            _slots[toIndex] = fromSlot;
            _slots[fromIndex] = new NetworkInventorySlotData();
        }
        else if (toSlot.itemId == fromSlot.itemId)
        {
            ItemData itemData = ItemDatabase.Instance?.GetItemById(fromSlot.itemId.ToString());
            if (itemData != null)
            {
                int maxStack = itemData.MaxStack;
                int space = maxStack - toSlot.count;
                if (space > 0)
                {
                    int moveAmount = Math.Min(fromSlot.count, space);
                    _slots[toIndex] = new NetworkInventorySlotData(toSlot.itemId, toSlot.count + moveAmount, toSlot.quality);
                    int remaining = fromSlot.count - moveAmount;
                    _slots[fromIndex] = remaining <= 0
                        ? new NetworkInventorySlotData()
                        : new NetworkInventorySlotData(fromSlot.itemId, remaining, fromSlot.quality);
                }
                else
                {
                    _slots[fromIndex] = toSlot;
                    _slots[toIndex] = fromSlot;
                }
            }
        }
        else
        {
            _slots[fromIndex] = toSlot;
            _slots[toIndex] = fromSlot;
        }
    }

    [ServerRpc(RequireOwnership = true)]
    public void RequestSetSelectedHotbarSlotServerRpc(int slotIndex, ServerRpcParams rpcParams = default)
    {
        if (!rpcParams.Receive.SenderClientId.Equals(OwnerClientId)) return;
        if (slotIndex < 0 || slotIndex >= _hotbarSize) return;

        _selectedHotbarSlot.Value = slotIndex;
    }

    // ==================== HELPER METHODS ====================

    private bool TryAddToSlotServer(int slotIndex, FixedString64Bytes itemId, int amount, int maxStack)
    {
        var slot = _slots[slotIndex];
        if (slot.IsEmpty)
        {
            int addAmount = Math.Min(amount, maxStack);
            _slots[slotIndex] = new NetworkInventorySlotData(itemId, addAmount);
            return true;
        }
        else if (slot.itemId == itemId && slot.count < maxStack)
        {
            int space = maxStack - slot.count;
            int addAmount = Math.Min(amount, space);
            _slots[slotIndex] = new NetworkInventorySlotData(itemId, slot.count + addAmount, slot.quality);
            return true;
        }
        return false;
    }

    private bool SetInventoryCapacity(int capacity)
    {
        if (capacity < 1 || capacity > MaxSupportedCapacity)
        {
            Debug.LogError($"[InventoryNetworkBridge] Inventory capacity {capacity} is outside the supported range 1-{MaxSupportedCapacity}.");
            return false;
        }

        _capacity = capacity;
        if (IsServer)
        {
            ResizeServerSlots(_capacity);
        }
        return true;
    }

    private void ResizeServerSlots(int capacity)
    {
        if (!IsServer) return;

        while (_slots.Count < capacity)
        {
            _slots.Add(new NetworkInventorySlotData());
        }

        while (_slots.Count > capacity)
        {
            _slots.RemoveAt(_slots.Count - 1);
        }
    }

    // ==================== PUBLIC API FOR LEGACY BRIDGE ====================

    public NetworkInventorySlotData GetSlotData(int index)
    {
        if (index < 0 || index >= _slots.Count) return new NetworkInventorySlotData();
        return _slots[index];
    }

    /// <summary>
    /// Adds an item to this player's authoritative network inventory from a server system.
    /// </summary>
    public bool TryAddItemServer(ItemData item, int amount, int quality = 0)
    {
        if (!IsServer || item == null || amount <= 0 || _slots.Count != _capacity) return false;

        long availableSpace = 0;
        for (int i = 0; i < _capacity; i++)
        {
            NetworkInventorySlotData slot = _slots[i];
            if (slot.IsEmpty)
            {
                availableSpace += item.MaxStack;
            }
            else if (slot.itemId == item.ItemID && slot.quality == quality && slot.count < item.MaxStack)
            {
                availableSpace += item.MaxStack - slot.count;
            }

            if (availableSpace >= amount) break;
        }

        if (availableSpace < amount) return false;

        int remaining = amount;
        for (int i = 0; i < _capacity && remaining > 0; i++)
        {
            NetworkInventorySlotData slot = _slots[i];
            if (!slot.IsEmpty && slot.itemId == item.ItemID && slot.quality == quality && slot.count < item.MaxStack)
            {
                int added = Math.Min(remaining, item.MaxStack - slot.count);
                _slots[i] = new NetworkInventorySlotData(slot.itemId, slot.count + added, slot.quality);
                remaining -= added;
            }
        }

        for (int i = 0; i < _capacity && remaining > 0; i++)
        {
            if (_slots[i].IsEmpty)
            {
                int added = Math.Min(remaining, item.MaxStack);
                _slots[i] = new NetworkInventorySlotData(item.ItemID, added, quality);
                remaining -= added;
            }
        }

        return remaining == 0;
    }

    // Send discovery only for an accepted pickup. Slot snapshots also carry loads and moves.
    public void CreditWorldPickup(FixedString64Bytes itemId)
    {
        if (!IsSpawned || !IsServer || itemId.IsEmpty) return;

        if (IsOwner)
        {
            DiscoverReceivedItem(itemId);
            return;
        }

        CreditWorldPickupClientRpc(itemId, new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
        });
    }

    [ClientRpc]
    private void CreditWorldPickupClientRpc(FixedString64Bytes itemId, ClientRpcParams clientRpcParams = default)
    {
        if (IsOwner) DiscoverReceivedItem(itemId);
    }

    private static void DiscoverReceivedItem(FixedString64Bytes itemId)
    {
        var recipes = PlayerRecipeManager.Instance;
        if (recipes != null)
        {
            recipes.DiscoverItem(ItemDatabase.Instance?.GetItemById(itemId.ToString()));
        }
    }

    /// <summary>
    /// Consumes the requested item amount from this player's authoritative network inventory on the server.
    /// </summary>
    public bool TryConsumeItemServer(FixedString64Bytes itemId, int amount)
    {
        if (!IsServer || itemId.IsEmpty || amount <= 0 || _slots.Count != _capacity) return false;

        int totalAvailable = 0;
        for (int i = 0; i < _capacity; i++)
        {
            NetworkInventorySlotData slot = _slots[i];
            if (!slot.IsEmpty && slot.itemId == itemId)
            {
                totalAvailable += slot.count;
                if (totalAvailable >= amount) break;
            }
        }

        if (totalAvailable < amount) return false;

        int remaining = amount;
        for (int i = 0; i < _capacity && remaining > 0; i++)
        {
            NetworkInventorySlotData slot = _slots[i];
            if (!slot.IsEmpty && slot.itemId == itemId)
            {
                int canRemove = Math.Min(slot.count, remaining);
                int newCount = slot.count - canRemove;
                _slots[i] = newCount <= 0
                    ? new NetworkInventorySlotData()
                    : new NetworkInventorySlotData(slot.itemId, newCount, slot.quality);
                remaining -= canRemove;
            }
        }

        return remaining == 0;
    }

    public bool HasItemLocally(FixedString64Bytes itemId, int amount)
    {
        if (!IsOwner || _localInventory == null) return false;
        ItemData itemData = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        if (itemData == null) return false;
        return _localInventory.HasItem(itemData, amount);
    }

    public bool TryAddItemLocally(ItemData item, int amount)
    {
        if (!IsOwner || _localInventory == null) return false;
        if (item == null || amount <= 0) return false;

        return _localInventory.TryAddItem(item, amount);
    }

    public bool TryRemoveItemLocally(ItemData item, int amount)
    {
        if (!IsOwner || _localInventory == null) return false;
        if (item == null || amount <= 0) return false;

        bool result = _localInventory.TryRemoveItem(item, amount);
        if (result)
        {
            RequestRemoveItemServerRpc(item.ItemID, amount);
        }
        return result;
    }
}
