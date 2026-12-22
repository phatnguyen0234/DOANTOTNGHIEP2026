using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network-serializable daily rotation state for a single ShopNPC.
/// </summary>
public struct NetworkShopRotationData : INetworkSerializable, IEquatable<NetworkShopRotationData>
{
    public FixedString64Bytes npcId;
    public int rotationSeed;
    public byte season;
    public int daysSinceLastRefresh;

    public Season SeasonValue => (Season)season;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref npcId);
        serializer.SerializeValue(ref rotationSeed);
        serializer.SerializeValue(ref season);
        serializer.SerializeValue(ref daysSinceLastRefresh);
    }

    public bool Equals(NetworkShopRotationData other)
    {
        return npcId == other.npcId &&
               rotationSeed == other.rotationSeed &&
               season == other.season &&
               daysSinceLastRefresh == other.daysSinceLastRefresh;
    }

    public override bool Equals(object obj)
    {
        return obj is NetworkShopRotationData other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(npcId.GetHashCode(), rotationSeed, season, daysSinceLastRefresh);
    }

    public static bool operator ==(NetworkShopRotationData left, NetworkShopRotationData right) => left.Equals(right);
    public static bool operator !=(NetworkShopRotationData left, NetworkShopRotationData right) => !left.Equals(right);
}

/// <summary>
/// Network-serializable remaining stock for a finite shop item on a specific ShopNPC.
/// </summary>
public struct NetworkShopStockData : INetworkSerializable, IEquatable<NetworkShopStockData>
{
    public FixedString64Bytes npcId;
    public byte cycleType;
    public FixedString64Bytes itemId;
    public int remainingStock;

    public StockCycleType CycleTypeValue => (StockCycleType)cycleType;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref npcId);
        serializer.SerializeValue(ref cycleType);
        serializer.SerializeValue(ref itemId);
        serializer.SerializeValue(ref remainingStock);
    }

    public bool Equals(NetworkShopStockData other)
    {
        return npcId == other.npcId &&
               cycleType == other.cycleType &&
               itemId == other.itemId &&
               remainingStock == other.remainingStock;
    }

    public override bool Equals(object obj)
    {
        return obj is NetworkShopStockData other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(npcId.GetHashCode(), cycleType, itemId.GetHashCode(), remainingStock);
    }

    public static bool operator ==(NetworkShopStockData left, NetworkShopStockData right) => left.Equals(right);
    public static bool operator !=(NetworkShopStockData left, NetworkShopStockData right) => !left.Equals(right);
}

/// <summary>
/// Server-authoritative network bridge for ShopNPC daily seed rotation sync (S4-T2)
/// and atomic server-side co-op shop purchases + finite stock sync.
/// </summary>
public class ShopNetworkBridge : NetworkBehaviour
{
    public static ShopNetworkBridge Instance { get; private set; }

    private readonly NetworkList<NetworkShopRotationData> _shopRotations = new NetworkList<NetworkShopRotationData>();
    private readonly NetworkList<NetworkShopStockData> _shopStocks = new NetworkList<NetworkShopStockData>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        _shopRotations.OnListChanged += OnShopRotationsChanged;
        _shopStocks.OnListChanged += OnShopStocksChanged;

        if (IsServer)
        {
            ShopNPC[] npcs = FindObjectsByType<ShopNPC>(FindObjectsSortMode.None);
            for (int i = 0; i < npcs.Length; i++)
            {
                if (npcs[i] != null)
                {
                    PublishShopRotation(npcs[i].NpcName, npcs[i].CurrentRotationSeed, npcs[i].CurrentSeason, npcs[i].DaysSinceLastRefresh);
                }
            }
        }
        else
        {
            ApplyAllRotationsToSceneNpcs();
            ApplyAllStocksToSceneNpcs();
        }
    }

    public override void OnNetworkDespawn()
    {
        _shopRotations.OnListChanged -= OnShopRotationsChanged;
        _shopStocks.OnListChanged -= OnShopStocksChanged;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// Server-only: publishes or updates a ShopNPC's daily rotation seed and season for all clients.
    /// </summary>
    public void PublishShopRotation(string npcId, int seed, Season season, int daysSinceLastRefresh)
    {
        if (!IsServer || !IsSpawned || string.IsNullOrEmpty(npcId)) return;

        FixedString64Bytes key = new FixedString64Bytes(npcId);
        NetworkShopRotationData entry = new NetworkShopRotationData
        {
            npcId = key,
            rotationSeed = seed,
            season = (byte)season,
            daysSinceLastRefresh = daysSinceLastRefresh
        };

        for (int i = 0; i < _shopRotations.Count; i++)
        {
            if (_shopRotations[i].npcId == key)
            {
                _shopRotations[i] = entry;
                return;
            }
        }

        _shopRotations.Add(entry);
    }

    /// <summary>
    /// Attempts to read a replicated shop rotation for the given ShopNPC name.
    /// </summary>
    public bool TryGetShopRotation(string npcId, out int seed, out Season season, out int daysSinceLastRefresh)
    {
        seed = 0;
        season = Season.Spring;
        daysSinceLastRefresh = 0;

        if (string.IsNullOrEmpty(npcId)) return false;

        FixedString64Bytes key = new FixedString64Bytes(npcId);
        for (int i = 0; i < _shopRotations.Count; i++)
        {
            if (_shopRotations[i].npcId == key)
            {
                seed = _shopRotations[i].rotationSeed;
                season = _shopRotations[i].SeasonValue;
                daysSinceLastRefresh = _shopRotations[i].daysSinceLastRefresh;
                return true;
            }
        }

        return false;
    }

    private void OnShopRotationsChanged(NetworkListEvent<NetworkShopRotationData> changeEvent)
    {
        if (IsServer) return;

        if (changeEvent.Type == NetworkListEvent<NetworkShopRotationData>.EventType.Full)
        {
            ApplyAllRotationsToSceneNpcs();
            return;
        }

        if (changeEvent.Type == NetworkListEvent<NetworkShopRotationData>.EventType.Add ||
            changeEvent.Type == NetworkListEvent<NetworkShopRotationData>.EventType.Insert ||
            changeEvent.Type == NetworkListEvent<NetworkShopRotationData>.EventType.Value)
        {
            ApplyRotationToMatchingNpc(changeEvent.Value);
        }
    }

    private void ApplyAllRotationsToSceneNpcs()
    {
        for (int i = 0; i < _shopRotations.Count; i++)
        {
            ApplyRotationToMatchingNpc(_shopRotations[i]);
        }
    }

    private static void ApplyRotationToMatchingNpc(NetworkShopRotationData data)
    {
        string targetId = data.npcId.ToString();
        ShopNPC[] npcs = FindObjectsByType<ShopNPC>(FindObjectsSortMode.None);
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] != null && string.Equals(npcs[i].NpcName, targetId, StringComparison.Ordinal))
            {
                npcs[i].ApplyNetworkRotation(data.rotationSeed, data.SeasonValue, data.daysSinceLastRefresh);
            }
        }
    }

    // ==================== ATOMIC SERVER PURCHASE & FINITE STOCK SYNC ====================

    public void RequestBuyItem(string npcName, StockCycleType cycleType, string itemId)
    {
        if (!IsSpawned || string.IsNullOrEmpty(npcName) || string.IsNullOrEmpty(itemId)) return;
        RequestBuyItemServerRpc(new FixedString64Bytes(npcName), (byte)cycleType, new FixedString64Bytes(itemId));
    }

    public void ClearStocksForNpcCycle(string npcName, StockCycleType cycleType)
    {
        if (!IsServer || !IsSpawned || string.IsNullOrEmpty(npcName)) return;

        FixedString64Bytes key = new FixedString64Bytes(npcName);
        byte targetCycle = (byte)cycleType;
        for (int i = _shopStocks.Count - 1; i >= 0; i--)
        {
            if (_shopStocks[i].npcId == key && _shopStocks[i].cycleType == targetCycle)
            {
                _shopStocks.RemoveAt(i);
            }
        }
    }

    public void ApplyStocksToNpc(ShopNPC npc)
    {
        if (IsServer || npc == null) return;

        bool changed = false;
        for (int i = 0; i < _shopStocks.Count; i++)
        {
            NetworkShopStockData entry = _shopStocks[i];
            if (string.Equals(npc.NpcName, entry.npcId.ToString(), StringComparison.Ordinal))
            {
                changed |= npc.ApplyNetworkStock(entry.CycleTypeValue, entry.itemId.ToString(), entry.remainingStock);
            }
        }

        if (changed && ShopManager.instance != null && ShopManager.instance.IsShopOpen && ShopManager.instance.CurrentShopNpc == npc)
        {
            ShopManager.instance.RefreshOpenShopSlots();
        }
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestBuyItemServerRpc(
        FixedString64Bytes npcId,
        byte cycleTypeByte,
        FixedString64Bytes itemId,
        ServerRpcParams rpcParams = default)
    {
        if (!IsServer) return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (NetworkManager == null ||
            !NetworkManager.ConnectedClients.TryGetValue(senderClientId, out NetworkClient client) ||
            client.PlayerObject == null)
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, -1);
            return;
        }

        PlayerMoney buyerMoney = client.PlayerObject.GetComponent<PlayerMoney>();
        InventoryNetworkBridge buyerInv =
            client.PlayerObject.GetComponent<InventoryNetworkBridge>() ??
            client.PlayerObject.GetComponentInChildren<InventoryNetworkBridge>();
        if (buyerMoney == null || buyerInv == null || !buyerInv.IsSpawned)
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, -1);
            return;
        }

        ShopNPC targetNpc = FindNpcByName(npcId.ToString());
        if (targetNpc == null)
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, -1);
            return;
        }

        ShopItem shopItem = targetNpc.FindActiveShopItem((StockCycleType)cycleTypeByte, itemId.ToString());
        if (shopItem == null || shopItem.itemData == null ||
            !targetNpc.IsServerPurchaseAllowed(shopItem, buyerInv))
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, -1);
            return;
        }

        if (shopItem.IsSoldOut)
        {
            if (!shopItem.IsUnlimited) UpsertStockEntry(npcId, cycleTypeByte, itemId, 0);
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, shopItem.stock);
            return;
        }

        int price = Mathf.Max(0, shopItem.itemData.BuyPrice);
        if (buyerMoney.CurrentMoney < price)
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, shopItem.stock);
            return;
        }

        if (price > 0 && !buyerMoney.TrySpendMoneyOnServer(price))
        {
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, shopItem.stock);
            return;
        }

        if (!buyerInv.TryAddItemServer(shopItem.itemData, 1))
        {
            if (price > 0) buyerMoney.AddMoneyOnServer(price);
            SendBuyResult(senderClientId, false, npcId, cycleTypeByte, itemId, shopItem.stock);
            return;
        }

        if (!shopItem.IsUnlimited)
        {
            shopItem.stock = Mathf.Max(0, shopItem.stock - 1);
            UpsertStockEntry(npcId, cycleTypeByte, itemId, shopItem.stock);
        }

        SendBuyResult(senderClientId, true, npcId, cycleTypeByte, itemId, shopItem.stock);
    }

    private void UpsertStockEntry(FixedString64Bytes npcId, byte cycleType, FixedString64Bytes itemId, int remainingStock)
    {
        NetworkShopStockData entry = new NetworkShopStockData
        {
            npcId = npcId,
            cycleType = cycleType,
            itemId = itemId,
            remainingStock = remainingStock
        };

        for (int i = 0; i < _shopStocks.Count; i++)
        {
            NetworkShopStockData current = _shopStocks[i];
            if (current.npcId == npcId && current.cycleType == cycleType && current.itemId == itemId)
            {
                _shopStocks[i] = entry;
                return;
            }
        }

        _shopStocks.Add(entry);
    }

    private void SendBuyResult(
        ulong targetClientId,
        bool success,
        FixedString64Bytes npcId,
        byte cycleTypeByte,
        FixedString64Bytes itemId,
        int remainingStock)
    {
        ClientRpcParams targetRpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams
            {
                TargetClientIds = new[] { targetClientId }
            }
        };
        NotifyBuyResultClientRpc(success, npcId, cycleTypeByte, itemId, remainingStock, targetRpcParams);
    }

    [ClientRpc]
    private void NotifyBuyResultClientRpc(
        bool success,
        FixedString64Bytes npcId,
        byte cycleTypeByte,
        FixedString64Bytes itemId,
        int remainingStock,
        ClientRpcParams clientRpcParams = default)
    {
        if (!IsServer && remainingStock >= 0)
        {
            FindNpcByName(npcId.ToString())?.ApplyNetworkStock(
                (StockCycleType)cycleTypeByte,
                itemId.ToString(),
                remainingStock);
        }

        if (!success)
        {
            SFXManager.Instance?.PlayError();
            ShopManager.instance?.RefreshOpenShopSlots();
            return;
        }

        SFXManager.Instance?.PlayLocal(SFXId.ShopBuy);

        ItemData boughtItem = ItemDatabase.Instance?.GetItemById(itemId.ToString());
        if (boughtItem != null)
        {
            PlayerRecipeManager.Instance?.DiscoverItem(boughtItem);
        }

        if (ShopManager.instance != null)
        {
            ShopManager.instance.RefreshOpenShopSlots();
            ShopManager.instance.CurrentShopNpc?.SyncObtainedMaterialsFromInventory();
        }
    }

    private void OnShopStocksChanged(NetworkListEvent<NetworkShopStockData> changeEvent)
    {
        if (IsServer) return;

        if (changeEvent.Type == NetworkListEvent<NetworkShopStockData>.EventType.Full)
        {
            ApplyAllStocksToSceneNpcs();
            return;
        }

        if (changeEvent.Type == NetworkListEvent<NetworkShopStockData>.EventType.Add ||
            changeEvent.Type == NetworkListEvent<NetworkShopStockData>.EventType.Insert ||
            changeEvent.Type == NetworkListEvent<NetworkShopStockData>.EventType.Value)
        {
            ApplyStockToMatchingNpc(changeEvent.Value);
        }
    }

    private void ApplyAllStocksToSceneNpcs()
    {
        for (int i = 0; i < _shopStocks.Count; i++)
        {
            ApplyStockToMatchingNpc(_shopStocks[i]);
        }
    }

    private static void ApplyStockToMatchingNpc(NetworkShopStockData data)
    {
        ShopNPC npc = FindNpcByName(data.npcId.ToString());
        if (npc == null) return;

        if (npc.ApplyNetworkStock(data.CycleTypeValue, data.itemId.ToString(), data.remainingStock) &&
            ShopManager.instance != null &&
            ShopManager.instance.IsShopOpen &&
            ShopManager.instance.CurrentShopNpc == npc)
        {
            ShopManager.instance.RefreshOpenShopSlots();
        }
    }

    private static ShopNPC FindNpcByName(string targetName)
    {
        if (string.IsNullOrEmpty(targetName)) return null;
        ShopNPC[] npcs = FindObjectsByType<ShopNPC>(FindObjectsSortMode.None);
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] != null && string.Equals(npcs[i].NpcName, targetName, StringComparison.Ordinal))
            {
                return npcs[i];
            }
        }
        return null;
    }
}
