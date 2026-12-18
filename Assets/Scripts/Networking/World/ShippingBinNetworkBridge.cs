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
        if (_shippingBin == null)
        {
            _shippingBin = GetComponent<ShippingBin>();
        }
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
    /// Called by the local ShippingBin when the player tries to deposit an item.
    /// Requests server validation and deposit.
    /// </summary>
    public void RequestDepositItem(FixedString64Bytes itemId, int amount, int quality = 0)
    {
        if (!IsSpawned) return;
        DepositItemServerRpc(itemId, amount, quality);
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

        // Ensure list exists for this client
        if (!_pendingShipmentsByClient.TryGetValue(senderClientId, out var list))
        {
            list = new List<NetworkInventorySlotData>();
            _pendingShipmentsByClient[senderClientId] = list;
        }

        // Check if item already exists in shipments (merge stacks)
        int existingIndex = list.FindIndex(s => s.itemId == itemId && s.quality == quality);
        if (existingIndex >= 0)
        {
            var existing = list[existingIndex];
            int maxStack = itemData.MaxStack;
            int newAmount = Mathf.Min(existing.count + amount, maxStack);
            list[existingIndex] = new NetworkInventorySlotData(itemId, newAmount, quality);
        }
        else
        {
            int clampedAmount = Mathf.Min(amount, itemData.MaxStack);
            list.Add(new NetworkInventorySlotData(itemId, clampedAmount, quality));
        }

        Debug.Log($"[ShippingBinNetworkBridge] Client {senderClientId} deposited {itemId} x{amount} (Quality: {quality})");
    }

    /// <summary>
    /// Called by TimeManager (server only) at end of day to process all pending shipments and award gold.
    /// </summary>
    public void ProcessEndOfDayShipments()
    {
        if (!IsServer) return;

        foreach (var kvp in _pendingShipmentsByClient)
        {
            ulong clientId = kvp.Key;
            var shipments = kvp.Value;

            if (shipments.Count == 0) continue;

            int dailyTotal = 0;
            Debug.Log($"--- END OF DAY SHIPPING SUMMARY for Client {clientId} ---");

            foreach (var shipment in shipments)
            {
                if (shipment.IsEmpty) continue;

                ItemData itemData = ItemDatabase.Instance?.GetItemById(shipment.itemId.ToString());
                if (itemData == null) continue;

                int revenue = itemData.SellPrice * shipment.count;
                dailyTotal += revenue;
                Debug.Log($"- Sold {shipment.count}x {itemData.ItemName} (Quality: {shipment.quality}): +{revenue}G");
            }

            if (dailyTotal > 0)
            {
                // Award gold via PlayerMoney ServerRpc (authoritative)
                AwardGoldToClient(clientId, dailyTotal);
                Debug.Log($"TOTAL DAILY INCOME for Client {clientId}: {dailyTotal}G");
            }
        }

        // Clear all shipments after processing
        _pendingShipmentsByClient.Clear();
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