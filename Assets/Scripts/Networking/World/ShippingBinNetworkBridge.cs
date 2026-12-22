using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-authoritative network bridge for the shared Shipping Bin.
/// Each connected player has their own pending shipments stored server-side.
/// Only the server processes end-of-day gold payout to prevent duplication.
/// </summary>
[RequireComponent(typeof(ShippingBin))]
public class ShippingBinNetworkBridge : NetworkBehaviour
{
    public static ShippingBinNetworkBridge Instance { get; private set; }

    [Header("References")]
    [Tooltip("Reference to the ShippingBin component on this GameObject (auto-resolved if empty).")]
    [SerializeField] private ShippingBin _shippingBin;

    /// <summary>
    /// Per-client pending shipments stored server-side.
    /// Key: ClientId, Value: List of NetworkInventorySlotData for that client's shipments.
    /// </summary>
    private readonly Dictionary<ulong, List<NetworkInventorySlotData>> _pendingShipmentsByClient = new Dictionary<ulong, List<NetworkInventorySlotData>>();

    private bool _isInitialized = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (_shippingBin == null)
        {
            _shippingBin = GetComponent<ShippingBin>();
        }
    }

    public override void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            if (NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
            }
        }

        _isInitialized = true;
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer && NetworkManager != null)
        {
            NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }

        _pendingShipmentsByClient.Clear();
        _isInitialized = false;
    }

    /// <summary>
    /// Called by the local ShippingBin when the player tries to deposit items from a specific hotbar slot.
    /// Server validates the slot, deducts the exact amount, preserves quality, and records the shipment.
    /// </summary>
    public void RequestDepositFromSlot(int slotIndex, FixedString64Bytes expectedItemId, int amount)
    {
        if (!IsSpawned || slotIndex < 0 || amount <= 0 || expectedItemId.IsEmpty) return;
        DepositFromSlotServerRpc(slotIndex, expectedItemId, amount);
    }

    /// <summary>
    /// Called by the local ShippingBin when the player tries to deposit an item.
    /// Requests server validation and deposit.
    /// </summary>
    public void RequestDepositItem(FixedString64Bytes itemId, int amount, int quality = 0)
    {
        if (!IsSpawned) return;
        DepositItemServerRpc(itemId, amount, quality);
    }

    [ServerRpc(RequireOwnership = false)]
    private void DepositFromSlotServerRpc(int slotIndex, FixedString64Bytes expectedItemId, int amount, ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;

        if (slotIndex < 0 || amount <= 0 || expectedItemId.IsEmpty) return;
        if (NetworkManager == null ||
            !NetworkManager.ConnectedClients.TryGetValue(senderClientId, out var client) ||
            client.PlayerObject == null)
        {
            return;
        }

        InventoryNetworkBridge invBridge =
            client.PlayerObject.GetComponent<InventoryNetworkBridge>() ??
            client.PlayerObject.GetComponentInChildren<InventoryNetworkBridge>();
        if (invBridge == null || !invBridge.IsSpawned || slotIndex >= invBridge.Slots.Count) return;

        NetworkInventorySlotData slot = invBridge.Slots[slotIndex];
        if (slot.IsEmpty || slot.itemId != expectedItemId || slot.count < amount) return;

        ItemData itemData = ItemDatabase.Instance?.GetItemById(slot.itemId.ToString());
        if (itemData == null || !itemData.CanSell)
        {
            Debug.LogWarning($"[ShippingBinNetworkBridge] Cannot ship item '{slot.itemId}' - invalid or not sellable.");
            return;
        }

        if (!invBridge.TryConsumeSlotServer(slotIndex, slot.itemId, amount)) return;

        RecordPendingShipment(senderClientId, slot.itemId, amount, slot.quality);

        ClientRpcParams targetRpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams
            {
                TargetClientIds = new[] { senderClientId }
            }
        };
        ConfirmDepositClientRpc(slot.itemId, amount, targetRpcParams);
    }

    [ClientRpc]
    private void ConfirmDepositClientRpc(FixedString64Bytes itemId, int amount, ClientRpcParams clientRpcParams = default)
    {
        if (ActManager.instance != null)
        {
            ActManager.instance.Action(QuestType.ShipItem);
        }

        Vector3 binPos = _shippingBin != null ? _shippingBin.transform.position : transform.position;
        SFXManager.Instance?.PlayWorldNetworked(SFXId.BinDeposit, binPos);

        ItemData itemData = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        string displayName = itemData != null ? itemData.ItemName : itemId.ToString();
        Debug.Log($"Tossed {amount}x {displayName} into the Shipping Bin.");
    }

    /// <summary>
    /// ServerRpc: Validates and records the deposited item for the sending client.
    /// </summary>
    [ServerRpc(RequireOwnership = false)]
    private void DepositItemServerRpc(FixedString64Bytes itemId, int amount, int quality, ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;

        if (amount <= 0 || itemId.IsEmpty) return;

        ItemData itemData = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        if (itemData == null || !itemData.CanSell)
        {
            Debug.LogWarning($"[ShippingBinNetworkBridge] Cannot ship item '{itemId}' - invalid or not sellable.");
            return;
        }

        RecordPendingShipment(senderClientId, itemId, amount, quality);
    }

    private void RecordPendingShipment(ulong clientId, FixedString64Bytes itemId, int amount, int quality)
    {
        if (!_pendingShipmentsByClient.TryGetValue(clientId, out var list))
        {
            list = new List<NetworkInventorySlotData>();
            _pendingShipmentsByClient[clientId] = list;
        }

        // Shipping bin stores total daily quantity per (itemId, quality) without MaxStack truncation.
        int existingIndex = list.FindIndex(s => s.itemId == itemId && s.quality == quality);
        if (existingIndex >= 0)
        {
            var existing = list[existingIndex];
            long totalCount = (long)existing.count + amount;
            int newAmount = totalCount > int.MaxValue ? int.MaxValue : (int)totalCount;
            list[existingIndex] = new NetworkInventorySlotData(itemId, newAmount, quality);
        }
        else
        {
            list.Add(new NetworkInventorySlotData(itemId, amount, quality));
        }

        Debug.Log($"[ShippingBinNetworkBridge] Client {clientId} deposited {itemId} x{amount} (Quality: {quality})");
    }

    /// <summary>
    /// Called by TimeManager / ShippingSettlement or quick-sell (P) on server to process all pending shipments.
    /// </summary>
    public void ProcessEndOfDayShipments()
    {
        ProcessEndOfDayShipments(notifySummary: false);
    }

    public void ProcessEndOfDayShipments(bool notifySummary)
    {
        if (!IsServer) return;

        foreach (var kvp in _pendingShipmentsByClient)
        {
            ulong clientId = kvp.Key;
            var shipments = kvp.Value;

            if (shipments.Count == 0) continue;

            ShippingSummary summary = new ShippingSummary();
            Debug.Log($"--- END OF DAY SHIPPING SUMMARY for Client {clientId} ---");

            foreach (var shipment in shipments)
            {
                if (shipment.IsEmpty) continue;

                ItemData itemData = ItemDatabase.Instance?.GetItemById(shipment.itemId.ToString());
                if (itemData == null) continue;

                int revenue = itemData.SellPrice * shipment.count;

                switch (itemData.ItemType)
                {
                    case ItemType.Crop:
                        summary.farming += revenue;
                        break;
                    case ItemType.AnimalProduct:
                        summary.ranch += revenue;
                        break;
                    case ItemType.Resource:
                    case ItemType.Material:
                        summary.mining += revenue;
                        break;
                    default:
                        summary.other += revenue;
                        break;
                }

                summary.total += revenue;
                Debug.Log($"- Sold {shipment.count}x {itemData.ItemName} (Quality: {shipment.quality}): +{revenue}G");
            }

            if (summary.total > 0)
            {
                AwardGoldToClient(clientId, summary.total);
                Debug.Log($"TOTAL DAILY INCOME for Client {clientId}: {summary.total}G");
            }

            if (notifySummary)
            {
                ClientRpcParams targetRpcParams = new ClientRpcParams
                {
                    Send = new ClientRpcSendParams
                    {
                        TargetClientIds = new[] { clientId }
                    }
                };
                NotifySettlementSummaryClientRpc(
                    summary.farming,
                    summary.ranch,
                    summary.mining,
                    summary.other,
                    summary.total,
                    targetRpcParams);
            }
        }

        // Clear all shipments after processing so subsequent deposits start fresh and sleep won't double-pay.
        _pendingShipmentsByClient.Clear();
        ShippingLedger.Clear();
    }

    [ClientRpc]
    private void NotifySettlementSummaryClientRpc(
        int farming,
        int ranch,
        int mining,
        int other,
        int total,
        ClientRpcParams clientRpcParams = default)
    {
        ShippingSettlement.RaiseSettlementCalculated(new ShippingSummary
        {
            farming = farming,
            ranch = ranch,
            mining = mining,
            other = other,
            total = total
        });
    }

    /// <summary>
    /// Requests the server to sell all deposited shipments.
    /// </summary>
    public void RequestProcessEndOfDayShipments()
    {
        if (!IsSpawned) return;

        if (IsServer)
        {
            ProcessEndOfDayShipments();
            return;
        }

        ProcessEndOfDayShipmentsServerRpc();
    }

    [ServerRpc(RequireOwnership = false)]
    private void ProcessEndOfDayShipmentsServerRpc(ServerRpcParams rpcParams = default)
    {
        ProcessEndOfDayShipments();
    }

    /// <summary>
    /// Server-side money award (executed only on the server, no RPC needed).
    /// Directly updates the client's PlayerMoney NetworkVariable.
    /// </summary>
    private void AwardGoldToClient(ulong targetClientId, int amount)
    {
        if (!IsServer) return;

        // Find the PlayerMoney component for this client
        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.ConnectedClients.TryGetValue(targetClientId, out var client) &&
            client.PlayerObject != null)
        {
            var playerMoney = client.PlayerObject.GetComponent<PlayerMoney>();
            if (playerMoney != null)
            {
                playerMoney.AddMoneyOnServer(amount);
                // [SFX-HOOK] Notify only the receiving client to play coin payout SFX.
                if (amount > 0)
                {
                    ClientRpcParams rpcParams = new ClientRpcParams
                    {
                        Send = new ClientRpcSendParams
                        {
                            TargetClientIds = new[] { targetClientId }
                        }
                    };
                    NotifyCoinPayoutClientRpc(rpcParams);
                }
            }
        }
    }

    [ClientRpc]
    private void NotifyCoinPayoutClientRpc(ClientRpcParams clientRpcParams = default)
    {
        SFXManager.Instance?.PlayLocal(SFXId.CoinPayout);
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (!IsServer) return;

        // Remove pending shipments for disconnected client
        if (_pendingShipmentsByClient.Remove(clientId))
        {
            Debug.Log($"[ShippingBinNetworkBridge] Cleared pending shipments for disconnected client {clientId}");
        }
    }

    // ==================== PUBLIC API FOR LEGACY BRIDGE ====================

    /// <summary>
    /// Returns the count of pending shipments for the local client (for UI display).
    /// </summary>
    public int GetLocalPendingShipmentCount()
    {
        if (!IsSpawned || NetworkManager.Singleton == null) return 0;

        ulong localClientId = NetworkManager.Singleton.LocalClientId;
        if (_pendingShipmentsByClient.TryGetValue(localClientId, out var list))
        {
            int total = 0;
            foreach (var s in list) total += s.count;
            return total;
        }
        return 0;
    }
}