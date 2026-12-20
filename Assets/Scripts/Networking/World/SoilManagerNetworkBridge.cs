using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network-serializable representation of a single farm soil/crop tile for NGO NetworkList replication.
/// Uses FixedString64Bytes instead of string or ScriptableObject references per NGO rules.
/// </summary>
public struct NetworkSoilTileData : INetworkSerializable, IEquatable<NetworkSoilTileData>
{
    public int x;
    public int y;
    public byte state;
    public bool wateredToday;
    public short growthDays;
    public short daysToMature;
    public FixedString64Bytes cropId;
    public bool isWithered;
    public byte fertilizer;
    public FixedString64Bytes originTileName;

    public Vector3Int Position => new Vector3Int(x, y, 0);
    public FarmCellState State => (FarmCellState)state;
    public FertilizerType Fertilizer => (FertilizerType)fertilizer;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref x);
        serializer.SerializeValue(ref y);
        serializer.SerializeValue(ref state);
        serializer.SerializeValue(ref wateredToday);
        serializer.SerializeValue(ref growthDays);
        serializer.SerializeValue(ref daysToMature);
        serializer.SerializeValue(ref cropId);
        serializer.SerializeValue(ref isWithered);
        serializer.SerializeValue(ref fertilizer);
        serializer.SerializeValue(ref originTileName);
    }

    public bool Equals(NetworkSoilTileData other)
    {
        return x == other.x &&
               y == other.y &&
               state == other.state &&
               wateredToday == other.wateredToday &&
               growthDays == other.growthDays &&
               daysToMature == other.daysToMature &&
               cropId == other.cropId &&
               isWithered == other.isWithered &&
               fertilizer == other.fertilizer &&
               originTileName == other.originTileName;
    }

    public override bool Equals(object obj)
    {
        return obj is NetworkSoilTileData other && Equals(other);
    }

    public override int GetHashCode()
    {
        HashCode hash = new HashCode();
        hash.Add(x);
        hash.Add(y);
        hash.Add(state);
        hash.Add(wateredToday);
        hash.Add(growthDays);
        hash.Add(daysToMature);
        hash.Add(cropId);
        hash.Add(isWithered);
        hash.Add(fertilizer);
        hash.Add(originTileName);
        return hash.ToHashCode();
    }

    public static bool operator ==(NetworkSoilTileData left, NetworkSoilTileData right) => left.Equals(right);
    public static bool operator !=(NetworkSoilTileData left, NetworkSoilTileData right) => !left.Equals(right);
}

/// <summary>
/// Server-authoritative network bridge for SoilManager.
/// Replicates tilled/watered soil, fertilizer, planted crops, growth stages, and harvests
/// across all clients, including late-joining clients.
/// </summary>
public class SoilManagerNetworkBridge : NetworkBehaviour
{
    public static SoilManagerNetworkBridge Instance { get; private set; }

    [Header("Scene References")]
    [Tooltip("Reference to the scene SoilManager (auto-resolved if empty).")]
    [SerializeField] private SoilManager _soilManager;

    private readonly NetworkList<NetworkSoilTileData> _soilTiles = new NetworkList<NetworkSoilTileData>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ResolveSoilManager();
        _soilTiles.OnListChanged += OnSoilTilesChanged;
    }

    public override void OnDestroy()
    {
        _soilTiles.OnListChanged -= OnSoilTilesChanged;
        if (Instance == this)
        {
            Instance = null;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        ResolveSoilManager();

        if (IsServer)
        {
            SyncAllFromSoilManager();
        }
        else
        {
            HydrateAllFromNetworkList();
        }
    }

    private void ResolveSoilManager()
    {
        if (_soilManager == null)
        {
            _soilManager = SoilManager.Instance != null
                ? SoilManager.Instance
                : FindFirstObjectByType<SoilManager>();
        }
    }

    // ==================== PUBLIC CLIENT REQUEST API ====================

    public void RequestTill(Vector3Int cellPos)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestTill ignored because bridge is not spawned.");
            return;
        }
        TillServerRpc(cellPos.x, cellPos.y);
    }

    public void RequestWater(Vector3Int cellPos)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestWater ignored because bridge is not spawned.");
            return;
        }
        WaterServerRpc(cellPos.x, cellPos.y);
    }

    public void RequestPlant(Vector3Int cellPos, string cropId)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestPlant ignored because bridge is not spawned.");
            return;
        }
        if (string.IsNullOrEmpty(cropId)) return;
        PlantServerRpc(cellPos.x, cellPos.y, new FixedString64Bytes(cropId));
    }

    public void RequestHarvest(Vector3Int cellPos)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestHarvest ignored because bridge is not spawned.");
            return;
        }
        HarvestServerRpc(cellPos.x, cellPos.y);
    }

    public void RequestApplyFertilizer(Vector3Int cellPos, FertilizerType fertilizerType)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestApplyFertilizer ignored because bridge is not spawned.");
            return;
        }
        ApplyFertilizerServerRpc(cellPos.x, cellPos.y, (byte)fertilizerType);
    }

    public void RequestClearCropTile(Vector3Int cellPos)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestClearCropTile ignored because bridge is not spawned.");
            return;
        }
        ClearCropTileServerRpc(cellPos.x, cellPos.y);
    }

    public void RequestClearSoil(Vector3Int cellPos)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[SoilManagerNetworkBridge] RequestClearSoil ignored because bridge is not spawned.");
            return;
        }
        ClearSoilServerRpc(cellPos.x, cellPos.y);
    }

    /// <summary>
    /// Server-only: pushes the entire SoilManager.currentFarmData.cells state into the NetworkList.
    /// Called on server spawn and after HandleNewDay().
    /// </summary>
    public void SyncAllFromSoilManager()
    {
        if (!IsServer || !IsSpawned) return;
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        var activeCells = new Dictionary<Vector3Int, NetworkSoilTileData>();
        foreach (FarmCell cell in _soilManager.currentFarmData.cells)
        {
            if (cell == null || cell.state == FarmCellState.Empty) continue;
            activeCells[cell.position] = CreateNetworkData(cell);
        }

        for (int i = _soilTiles.Count - 1; i >= 0; i--)
        {
            if (activeCells.Remove(_soilTiles[i].Position, out NetworkSoilTileData data))
                _soilTiles[i] = data;
            else
                _soilTiles.RemoveAt(i);
        }
        foreach (NetworkSoilTileData data in activeCells.Values) _soilTiles.Add(data);
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = false)]
    private void TillServerRpc(int x, int y, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        // [MP-HOOK] Prevent tilling soil underneath a placed structure.
        if (PlaceableNetworkBridge.IsStructureAtCell(pos)) return;
        FarmCell existing = _soilManager.currentFarmData.GetCell(pos);
        if (existing != null && existing.state != FarmCellState.Empty) return;

        _soilManager.Tilled(pos);
        UpsertCell(pos);
    }

    [ServerRpc(RequireOwnership = false)]
    private void WaterServerRpc(int x, int y, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (!_soilManager.CanWater(pos)) return;

        _soilManager.WaterSoil(pos);
        UpsertCell(pos);
    }

    [ServerRpc(RequireOwnership = false)]
    private void PlantServerRpc(int x, int y, FixedString64Bytes cropId, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (!_soilManager.IsTilled(pos)) return;

        CropData cropData = _soilManager.GetCropData(cropId.ToString());
        if (cropData == null)
        {
            Debug.LogWarning($"[SoilManagerNetworkBridge] Unknown cropId '{cropId}' on PlantServerRpc.");
            return;
        }

        if (_soilManager.SpawnAndPlantCrop(pos, cropData))
        {
            UpsertCell(pos);
        }
    }

    [ServerRpc(RequireOwnership = false)]
    private void HarvestServerRpc(int x, int y, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        FarmCell cell = _soilManager.currentFarmData.GetCell(pos);
        if (cell == null || cell.state != FarmCellState.ReadyToHarvest) return;

        if (!_soilManager.farmCells.TryGetValue(pos, out CropTile crop) || crop == null) return;

        GameObject playerObj = null;
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.ConnectedClients.TryGetValue(senderClientId, out var client) &&
            client.PlayerObject != null)
        {
            playerObj = client.PlayerObject.gameObject;
        }

        CropQuality harvestQuality = QualityCalculator.DetermineQuality(cell.fertilizer);
        if (crop.GetDropTable() != null)
        {
            DropContext context = new DropContext(
                source: crop.gameObject,
                player: playerObj != null ? playerObj : gameObject,
                tool: null,
                toolLevel: 1,
                dropMultiplier: 1f,
                luck: 0f
            );
            DropSystem.TriggerDrop(crop, context);
        }
        else if (crop.CropData != null && crop.CropData.harvestItem != null)
        {
            int amount = Mathf.Max(1, crop.CropData.harvestAmount);
            Vector3 harvestPos = crop.transform.position;
            if (ItemDropSpawner.Instance != null)
            {
                ItemDropSpawner.Instance.SpawnDrop(crop.CropData.harvestItem, amount, harvestPos, harvestQuality);
            }
        }

        if (crop.Harvest())
        {
            cell.state = FarmCellState.Growing;
            cell.growthDays = crop.currentGrowthStage;
        }
        else
        {
            _soilManager.farmCells.Remove(pos);
            cell.state = FarmCellState.Tilled;
            cell.cropId = null;
            cell.growthDays = 0;
            Destroy(crop.gameObject);
        }

        UpsertCell(pos);
    }

    [ServerRpc(RequireOwnership = false)]
    private void ApplyFertilizerServerRpc(int x, int y, byte fertilizerType, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (_soilManager.ApplyFertilizer(pos, (FertilizerType)fertilizerType))
        {
            UpsertCell(pos);
        }
    }

    [ServerRpc(RequireOwnership = false)]
    private void ClearCropTileServerRpc(int x, int y, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (_soilManager.currentFarmData.GetCell(pos)?.isWithered != true) return;
        _soilManager.ClearCropTile(pos);
        UpsertCell(pos);
    }

    [ServerRpc(RequireOwnership = false)]
    private void ClearSoilServerRpc(int x, int y, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (!_soilManager.IsTilled(pos)) return;
        _soilManager.ClearSoil(pos);
        UpsertCell(pos);
    }

    // ==================== SERVER NETWORKLIST HELPERS ====================

    private void UpsertCell(Vector3Int pos)
    {
        if (!IsServer || _soilManager == null || _soilManager.currentFarmData == null) return;

        FarmCell cell = _soilManager.currentFarmData.GetCell(pos);
        bool active = cell != null && cell.state != FarmCellState.Empty;
        for (int i = 0; i < _soilTiles.Count; i++)
        {
            if (_soilTiles[i].Position != pos) continue;
            if (active) _soilTiles[i] = CreateNetworkData(cell);
            else _soilTiles.RemoveAt(i);
            return;
        }
        if (active) _soilTiles.Add(CreateNetworkData(cell));
    }

    private static NetworkSoilTileData CreateNetworkData(FarmCell cell)
    {
        return new NetworkSoilTileData
        {
            x = cell.position.x,
            y = cell.position.y,
            state = (byte)cell.state,
            wateredToday = cell.wateredToday,
            growthDays = (short)cell.growthDays,
            daysToMature = (short)cell.daysToMature,
            cropId = new FixedString64Bytes(cell.cropId ?? string.Empty),
            isWithered = cell.isWithered,
            fertilizer = (byte)cell.fertilizer,
            originTileName = new FixedString64Bytes(cell.originTileName ?? string.Empty)
        };
    }

    // ==================== CLIENT REPLICATION ====================

    private void OnSoilTilesChanged(NetworkListEvent<NetworkSoilTileData> changeEvent)
    {
        if (IsServer) return;

        ResolveSoilManager();
        if (_soilManager == null) return;

        switch (changeEvent.Type)
        {
            case NetworkListEvent<NetworkSoilTileData>.EventType.Add:
            case NetworkListEvent<NetworkSoilTileData>.EventType.Insert:
            case NetworkListEvent<NetworkSoilTileData>.EventType.Value:
                _soilManager.ApplyNetworkTileState(changeEvent.Value);
                break;

            case NetworkListEvent<NetworkSoilTileData>.EventType.Remove:
            case NetworkListEvent<NetworkSoilTileData>.EventType.RemoveAt:
                _soilManager.RemoveNetworkTileState(changeEvent.Value.Position, changeEvent.Value.originTileName.ToString());
                break;

            case NetworkListEvent<NetworkSoilTileData>.EventType.Clear:
            case NetworkListEvent<NetworkSoilTileData>.EventType.Full:
                HydrateAllFromNetworkList();
                break;
        }
    }

    public void HydrateAllFromNetworkList()
    {
        if (!IsSpawned || IsServer) return;

        ResolveSoilManager();
        if (_soilManager == null || _soilManager.currentFarmData == null) return;

        var activeCells = new HashSet<Vector3Int>();
        for (int i = 0; i < _soilTiles.Count; i++) activeCells.Add(_soilTiles[i].Position);
        var localCells = _soilManager.currentFarmData.cells;
        for (int i = localCells.Count - 1; i >= 0; i--)
        {
            if (!activeCells.Contains(localCells[i].position))
                _soilManager.RemoveNetworkTileState(localCells[i].position);
        }

        for (int i = 0; i < _soilTiles.Count; i++)
        {
            _soilManager.ApplyNetworkTileState(_soilTiles[i]);
        }
    }
}
