using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// NetworkBehaviour for WorldItem pickups with server-authoritative anti-duplication.
/// Handles pickup requests, ownership validation, and networked despawning.
/// </summary>
[RequireComponent(typeof(WorldItem))]
public class WorldItemNetworkBehaviour : NetworkBehaviour
{
    [Header("References")]
    [Tooltip("Reference to the WorldItem component on this GameObject (auto-resolved if empty).")]
    [SerializeField] private WorldItem _worldItem;

    /// <summary>
    /// Networked item data for pickup sync.
    /// </summary>
    private readonly NetworkVariable<NetworkInventorySlotData> _itemData = new NetworkVariable<NetworkInventorySlotData>(
        new NetworkInventorySlotData(), NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<Vector2> _landingPosition = new NetworkVariable<Vector2>(
        Vector2.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<bool> _hasLandingPosition = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    /// <summary>
    /// Server-side flag to prevent duplicate pickups.
    /// </summary>
    private bool _isCollectedOnServer = false;

    /// <summary>
    /// Tracks if this NetworkObject was spawned via NetworkObject.Spawn (true) or is a scene object (false).
    /// </summary>
    private bool _wasNetworkSpawned = false;

    public NetworkInventorySlotData ItemData => _itemData.Value;
    public WorldItem WorldItem => _worldItem;
    public bool WasNetworkSpawned => _wasNetworkSpawned;

    private void Awake()
    {
        if (_worldItem == null)
        {
            _worldItem = GetComponent<WorldItem>();
        }
    }

    public override void OnNetworkSpawn()
    {
        _wasNetworkSpawned = true;

        if (IsServer)
        {
            // Initialize from the local WorldItem if not already set
            if (_itemData.Value.IsEmpty && _worldItem != null)
            {
                _itemData.Value = new NetworkInventorySlotData(
                    _worldItem.Item?.ItemID ?? "",
                    _worldItem.Amount,
                    (int)_worldItem.Quality
                );
            }
        }
        else
        {
            // Client: apply networked item data to local WorldItem
            ApplyNetworkDataToLocal();
        }
    }

    public override void OnNetworkDespawn()
    {
        _wasNetworkSpawned = false;
    }

    /// <summary>
    /// Called by local WorldItem when player enters pickup range.
    /// Requests server-authoritative pickup.
    /// </summary>
    public void RequestPickup()
    {
        if (!IsSpawned) return;
        if (!CanPickupLocally()) return;

        RequestPickupServerRpc();
    }

    /// <summary>
    /// Local check: only the owner player (or offline singleplayer) can request pickup.
    /// </summary>
    private bool CanPickupLocally()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return true; // Offline/singleplayer
        }

        // Check if the interactor is the local player's avatar
        var localAvatar = PlayerNetworkAvatar.LocalInstance;
        if (localAvatar == null || localAvatar.ItemCollector == null) return false;

        // The ItemCollector handles the actual trigger; we just ensure we're not a remote avatar
        return localAvatar.IsOwner && localAvatar.InventoryNetworkBridge != null &&
            localAvatar.InventoryNetworkBridge.IsLocalInventoryBound;
    }

    /// <summary>
    /// ServerRpc: Validates and grants the item to the requesting client.
    /// </summary>
    [ServerRpc(RequireOwnership = false)]
    private void RequestPickupServerRpc(ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;

        // Anti-duplication: only allow one pickup
        if (_isCollectedOnServer || _worldItem == null || !_worldItem.CanPickup)
        {
            Debug.Log($"[WorldItemNetworkBehaviour] Pickup denied - already collected on server.");
            return;
        }

        // Validate the item data is valid
        if (_itemData.Value.IsEmpty)
        {
            Debug.LogWarning($"[WorldItemNetworkBehaviour] Pickup denied - item data is empty.");
            return;
        }

        // Mark as collected to prevent race conditions
        _isCollectedOnServer = true;

        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.ConnectedClients.TryGetValue(senderClientId, out var client) &&
            client.PlayerObject != null && IsCollectorInRange(client.PlayerObject))
        {
            InventoryNetworkBridge inventoryBridge =
                client.PlayerObject.GetComponent<InventoryNetworkBridge>() ??
                client.PlayerObject.GetComponentInChildren<InventoryNetworkBridge>();

            if (inventoryBridge != null)
            {
                ItemData itemData = ItemDatabase.Instance?.GetItemById(_itemData.Value.itemId.ToString());
                bool added = inventoryBridge.TryAddItemServer(itemData, _itemData.Value.count, _itemData.Value.quality);

                if (added)
                {
                    inventoryBridge.CreditWorldPickup(_itemData.Value.itemId);
                    Debug.Log($"[WorldItemNetworkBehaviour] Client {senderClientId} picked up {_itemData.Value.itemId} x{_itemData.Value.count}");
                    // Server despawns the NetworkObject so all clients remove it cleanly.
                    DespawnOnServer();
                }
                else
                {
                    // Inventory full - revert collection flag so another attempt can be made
                    _isCollectedOnServer = false;
                    // Notify the specific client that pickup failed (inventory full)
                    PickupFailedClientRpc(new ClientRpcParams
                    {
                        Send = new ClientRpcSendParams { TargetClientIds = new[] { senderClientId } }
                    });
                }
            }
            else
            {
                Debug.LogWarning($"[WorldItemNetworkBehaviour] No InventoryNetworkBridge found for client {senderClientId}");
                _isCollectedOnServer = false;
            }
        }
        else
        {
            _isCollectedOnServer = false;
        }
    }

    private bool IsCollectorInRange(NetworkObject player)
    {
        var collector = player.GetComponentInChildren<ItemCollector>();
        if (collector == null) return false;

        // Owners animate magnet movement locally. The shared landing point is the server's reference.
        Vector2 landing = _hasLandingPosition.Value ? _landingPosition.Value : (Vector2)transform.position;
        float reach = collector.EffectiveMagnetRadius + 0.75f;
        return (landing - (Vector2)collector.transform.position).sqrMagnitude <= reach * reach;
    }

    private void DespawnOnServer()
    {
        if (!IsServer) return;

        if (NetworkObject != null && NetworkObject.IsSpawned)
        {
            NetworkObject.Despawn(true);
        }
        else if (_worldItem != null)
        {
            _worldItem.MarkAsCollected();
            Destroy(_worldItem.gameObject);
        }
    }

    [ClientRpc]
    private void PickupFailedClientRpc(ClientRpcParams clientRpcParams = default)
    {
        // Notify local player that pickup failed (inventory full)
        if (IsOwner || IsClient)
        {
            Debug.Log("[WorldItemNetworkBehaviour] Pickup failed - inventory full.");
            // Could trigger a UI notification here
        }
    }

    /// <summary>
    /// Applies networked item data to the local WorldItem component.
    /// </summary>
    private void ApplyNetworkDataToLocal()
    {
        if (_worldItem == null || _itemData.Value.IsEmpty) return;

        ItemData itemData = ItemDatabase.Instance?.GetItemById(_itemData.Value.itemId.ToString());
        if (itemData != null)
        {
            Vector3? landingPos = _hasLandingPosition.Value
                ? new Vector3(_landingPosition.Value.x, _landingPosition.Value.y, 0f)
                : (Vector3?)null;
            _worldItem.Initialize(itemData, _itemData.Value.count, landingPos, (CropQuality)_itemData.Value.quality);
        }
    }

    /// <summary>
    /// Server-side initialization for network-spawned items (called before NetworkObject.Spawn).
    /// </summary>
    public void InitializeServerData(ItemData itemData, int amount, CropQuality quality, Vector3? landingPos = null)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

        _itemData.Value = new NetworkInventorySlotData(itemData?.ItemID ?? "", amount, (int)quality);
        _hasLandingPosition.Value = landingPos.HasValue;
        if (landingPos.HasValue)
        {
            _landingPosition.Value = new Vector2(landingPos.Value.x, landingPos.Value.y);
        }
    }
}
