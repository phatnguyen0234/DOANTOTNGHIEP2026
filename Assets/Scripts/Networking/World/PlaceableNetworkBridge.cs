using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Network-serializable record of a placed world structure for NGO NetworkList replication.
/// Uses unmanaged primitives and FixedString64Bytes per NGO 2.x rules.
/// </summary>
public struct NetworkPlacedStructureData : INetworkSerializable, IEquatable<NetworkPlacedStructureData>
{
    public int x;
    public int y;
    public byte structureType;
    public FixedString64Bytes itemId;
    public ulong networkObjectId;

    public Vector3Int Cell => new Vector3Int(x, y, 0);
    public PlaceableStructureType StructureType => (PlaceableStructureType)structureType;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref x);
        serializer.SerializeValue(ref y);
        serializer.SerializeValue(ref structureType);
        serializer.SerializeValue(ref itemId);
        serializer.SerializeValue(ref networkObjectId);
    }

    public bool Equals(NetworkPlacedStructureData other)
    {
        return x == other.x &&
               y == other.y &&
               structureType == other.structureType &&
               itemId == other.itemId &&
               networkObjectId == other.networkObjectId;
    }

    public override bool Equals(object obj)
    {
        return obj is NetworkPlacedStructureData other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(x, y, structureType, itemId.GetHashCode(), networkObjectId);
    }

    public static bool operator ==(NetworkPlacedStructureData left, NetworkPlacedStructureData right) => left.Equals(right);
    public static bool operator !=(NetworkPlacedStructureData left, NetworkPlacedStructureData right) => !left.Equals(right);
}

/// <summary>
/// Server-authoritative network bridge for unified placeable structures (Bed, Chest, CraftingTable, etc.).
/// Shares the exact grid coordinate system with FarmInputController and SoilManager to prevent overlaps.
/// </summary>
public class PlaceableNetworkBridge : NetworkBehaviour
{
    [Serializable]
    public struct CustomPlaceableEntry
    {
        [Tooltip("Exact ItemData.ItemID for this custom placeable structure.")]
        public string itemId;
        [Tooltip("Networked prefab with NetworkObject and PlaceableStructure components.")]
        public GameObject networkPrefab;
    }

    public static PlaceableNetworkBridge Instance { get; private set; }

    [Header("Grid Reference")]
    [Tooltip("Ground Tilemap shared with FarmInputController and SoilManager (auto-resolved if empty).")]
    [SerializeField] private Tilemap _groundTileMap;

    [Header("Placeable Network Prefabs")]
    [Tooltip("Networked Bed prefab (must have NetworkObject and PlaceableStructure with StructureType = Bed).")]
    [SerializeField] private GameObject _bedNetworkPrefab;

    [Tooltip("Networked Chest prefab (must have NetworkObject, Chest, ChestNetworkBehaviour, and PlaceableStructure).")]
    [SerializeField] private GameObject _chestNetworkPrefab;

    [Tooltip("Networked CraftingTable prefab (must have NetworkObject and PlaceableStructure with StructureType = CraftingTable).")]
    [SerializeField] private GameObject _craftingTableNetworkPrefab;

    [Tooltip("Optional mapping for additional custom placeable items by ItemID.")]
    [SerializeField] private List<CustomPlaceableEntry> _customPlaceables = new();

    [Header("Placement Rules")]
    [Tooltip("Maximum grid distance in cells (Chebyshev distance) allowed from player to placed cell.")]
    [SerializeField, Min(1)] private int _maxReachCells = 1;

    private readonly NetworkList<NetworkPlacedStructureData> _placedStructures = new NetworkList<NetworkPlacedStructureData>();
    private readonly Dictionary<Vector3Int, NetworkObject> _serverSpawnedObjects = new();
    private bool _restoreChests;

    // Local fallback registry for Play Solo mode (and fast local lookup when offline).
    private static readonly Dictionary<Vector3Int, PlaceableStructure> _localStructures = new();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ResolveGroundTileMap();
    }

    public override void OnNetworkSpawn()
    {
        ResolveGroundTileMap();
        _placedStructures.OnListChanged += OnPlacedStructuresChanged;
        _restoreChests = IsServer;

        if (!IsServer)
        {
            for (int i = 0; i < _placedStructures.Count; i++)
            {
                ApplyMetadataToSpawnedClientObject(_placedStructures[i]);
            }
        }
    }

    private void LateUpdate()
    {
        if (!_restoreChests || !IsSpawned) return;
        _restoreChests = false;
        // SaveManager and SoilManager have loaded the farm by the first LateUpdate.
        foreach (ChestSaveData saved in ChestStorage.GetPlacedChests())
        {
            var item = ItemDatabase.Instance?.GetItemById(saved.placedItemId);
            if (item == null || item.PlaceableType != PlaceableStructureType.Chest || !CanPlaceAtCell(saved.placedCell)) continue;
            var prefab = ResolvePrefab(item);
            if (prefab != null) SpawnNetworkStructure(prefab, item, saved.placedCell, saved.chestId);
        }
    }

    public override void OnNetworkDespawn()
    {
        _placedStructures.OnListChanged -= OnPlacedStructuresChanged;
        _serverSpawnedObjects.Clear();
        _restoreChests = false;
    }

    public override void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
        _localStructures.Clear();
        base.OnDestroy();
    }

    /// <summary>
    /// Returns true if any placed structure occupies the specified grid cell.
    /// </summary>
    public static bool IsStructureAtCell(Vector3Int cell)
    {
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked && Instance != null && Instance.IsSpawned)
        {
            for (int i = 0; i < Instance._placedStructures.Count; i++)
            {
                if (Instance._placedStructures[i].x == cell.x && Instance._placedStructures[i].y == cell.y)
                {
                    return true;
                }
            }
            return false;
        }

        return _localStructures.TryGetValue(cell, out PlaceableStructure existing) && existing != null;
    }

    public static bool IsPlacedChestAtCell(Vector3Int cell)
    {
        if (Instance != null && Instance.IsSpawned)
        {
            int index = Instance.FindPlacedStructureIndex(cell);
            return index >= 0 && Instance._placedStructures[index].StructureType == PlaceableStructureType.Chest;
        }
        return _localStructures.TryGetValue(cell, out var structure) && structure != null &&
            structure.StructureType == PlaceableStructureType.Chest;
    }

    /// <summary>
    /// Validates that a cell is free of tilled/planted soil, trees, rocks, and existing placed structures.
    /// </summary>
    public static bool CanPlaceAtCell(Vector3Int cell)
    {
        if (IsStructureAtCell(cell))
        {
            return false;
        }

        SoilManager soil = SoilManager.Instance;
        if (soil != null)
        {
            if (soil.currentFarmData != null)
            {
                FarmCell farmCell = soil.currentFarmData.GetCell(cell);
                if (farmCell != null && farmCell.state != FarmCellState.Empty)
                {
                    return false;
                }
            }

            if (soil.treeCells.TryGetValue(cell, out Tree tree) && tree != null && !tree.IsFelled)
            {
                return false;
            }

            if (soil.rockCells.TryGetValue(cell, out Rock rock) && rock != null)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Registers a locally placed structure in Play Solo mode.
    /// </summary>
    public static void UnregisterLocalStructure(Vector3Int cell, PlaceableStructure structure)
    {
        if (_localStructures.TryGetValue(cell, out PlaceableStructure existing) && existing == structure)
        {
            _localStructures.Remove(cell);
        }
    }

    /// <summary>
    /// Client/Solo entry point to place a structure at the given grid cell.
    /// </summary>
    public bool RequestPlaceStructure(Vector3Int cell, ItemData itemData, Tilemap fallbackTileMap = null)
    {
        if (itemData == null || !itemData.IsPlaceable) return false;
        if (!CanPlaceAtCell(cell)) return false;

        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked)
        {
            if (!IsSpawned)
            {
                Debug.LogWarning("[PlaceableNetworkBridge] Cannot place structure: PlaceableNetworkBridge is not spawned.");
                return false;
            }

            RequestPlaceStructureServerRpc(cell.x, cell.y, itemData.ItemID);
            return true;
        }

        return PlaceStructureLocally(cell, itemData, fallbackTileMap);
    }

    /// <summary>
    /// Client/Solo entry point to remove a placed structure with a Pickaxe and drop its item.
    /// </summary>
    public bool RequestRemoveStructure(Vector3Int cell)
    {
        if (!IsStructureAtCell(cell)) return false;

        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked)
        {
            if (!IsSpawned) return false;
            int index = FindPlacedStructureIndex(cell);
            if (index < 0) return false;
            RequestRemoveStructureServerRpc(cell.x, cell.y, _placedStructures[index].networkObjectId);
            return true;
        }

        if (_localStructures.TryGetValue(cell, out PlaceableStructure structure) && structure != null)
        {
            string itemId = structure.SourceItemId;
            Vector3 dropPos = structure.transform.position;
            Chest chest = structure.StructureType == PlaceableStructureType.Chest ? structure.GetComponent<Chest>() : null;
            if (structure.StructureType == PlaceableStructureType.Chest && !TrySpillChest(chest, itemId, dropPos)) return false;
            _localStructures.Remove(cell);
            Destroy(structure.gameObject);

            if (chest == null) DropItemForStructure(itemId, dropPos);
            // [SFX-HOOK] Play reclaim structure sound once in solo mode (without wood_break).
            SFXManager.Instance?.PlayWorld(SFXId.ReclaimStructure, dropPos);
            return true;
        }

        return false;
    }

    [ServerRpc(RequireOwnership = false)]
    public void RequestPlaceStructureServerRpc(int x, int y, FixedString64Bytes itemId, ServerRpcParams rpcParams = default)
    {
        if (!IsServer) return;

        ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(itemId.ToString()) : null;
        if (itemData == null || !itemData.IsPlaceable)
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] Rejected placement for unknown or non-placeable item '{itemId}'.");
            return;
        }

        Vector3Int cell = new Vector3Int(x, y, 0);
        if (!CanPlaceAtCell(cell))
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] Rejected placement at {cell}: cell is occupied by soil, resource, or another structure.");
            return;
        }

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (!TryGetPlayerAvatar(senderClientId, out PlayerNetworkAvatar avatar))
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] Rejected placement for client {senderClientId}: PlayerNetworkAvatar not found.");
            return;
        }

        if (!IsWithinReach(avatar.transform.position, cell))
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] Rejected placement at {cell} for client {senderClientId}: out of reach from {avatar.transform.position}.");
            return;
        }

        GameObject prefab = ResolvePrefab(itemData);
        if (prefab == null)
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] No network prefab assigned for placeable '{itemData.ItemID}' ({itemData.PlaceableType}).");
            return;
        }

        InventoryNetworkBridge invBridge = avatar.InventoryNetworkBridge != null
            ? avatar.InventoryNetworkBridge
            : avatar.GetComponent<InventoryNetworkBridge>();
        if (invBridge == null || !invBridge.TryConsumeItemServer(itemId, 1))
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] Rejected placement of '{itemId}' for client {senderClientId}: missing item in server InventoryNetworkBridge.");
            return;
        }

        if (!SpawnNetworkStructure(prefab, itemData, cell))
        {
            invBridge.TryAddItemServer(itemData, 1);
            return;
        }
        // [SFX-HOOK] Broadcast structure placement SFX to all clients on live placement.
        PlayStructureSfxClientRpc(true, _serverSpawnedObjects[cell].transform.position);
    }

    private bool SpawnNetworkStructure(GameObject prefab, ItemData item, Vector3Int cell, string savedChestId = null)
    {
        if (!prefab.TryGetComponent<NetworkObject>(out _) ||
            (item.PlaceableType == PlaceableStructureType.Chest &&
                (!prefab.TryGetComponent<Chest>(out _) || !prefab.TryGetComponent<ChestNetworkBehaviour>(out _) ||
                 !NetworkManager.NetworkConfig.Prefabs.Contains(prefab)))) return false;

        Vector3 spawnPos = GetCellCenterWorld(cell);
        spawnPos.z = 0f;
        GameObject spawnedGo = Instantiate(prefab, spawnPos, Quaternion.identity);
        NetworkObject netObj = spawnedGo.GetComponent<NetworkObject>();
        PlaceableStructure structure = spawnedGo.GetComponent<PlaceableStructure>() ?? spawnedGo.AddComponent<PlaceableStructure>();
        structure.InitializeStructure(item.PlaceableType, item.ItemID, cell);
        Chest chest = item.PlaceableType == PlaceableStructureType.Chest ? spawnedGo.GetComponent<Chest>() : null;
        chest?.InitializePlacement(savedChestId ?? Guid.NewGuid().ToString("N"), savedChestId != null);

        try
        {
            netObj.Spawn(true);
        }
        catch (Exception exception)
        {
            if (chest != null) ChestStorage.Unregister(chest);
            if (netObj.IsSpawned) netObj.Despawn(true);
            else Destroy(spawnedGo);
            Debug.LogWarning($"[PlaceableNetworkBridge] Placement spawn failed ({exception.GetType().Name}).");
            return false;
        }

        _serverSpawnedObjects[cell] = netObj;

        _placedStructures.Add(new NetworkPlacedStructureData
        {
            x = cell.x,
            y = cell.y,
            structureType = (byte)item.PlaceableType,
            itemId = new FixedString64Bytes(item.ItemID),
            networkObjectId = netObj.NetworkObjectId
        });
        if (chest != null) ChestStorage.Store(chest);
        return true;
    }

    [ServerRpc(RequireOwnership = false)]
    public void RequestRemoveStructureServerRpc(int x, int y, ulong expectedObjectId, ServerRpcParams rpcParams = default)
    {
        if (!IsServer) return;

        Vector3Int cell = new Vector3Int(x, y, 0);
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (!TryGetPlayerAvatar(senderClientId, out PlayerNetworkAvatar avatar)) return;
        if (!IsWithinReach(avatar.transform.position, cell)) return;

        int listIndex = FindPlacedStructureIndex(cell);
        if (listIndex < 0) return;

        NetworkPlacedStructureData data = _placedStructures[listIndex];
        if (data.networkObjectId != expectedObjectId) return;

        bool isChest = data.StructureType == PlaceableStructureType.Chest;
        _serverSpawnedObjects.TryGetValue(cell, out NetworkObject netObj);
        Vector3 dropPos = netObj != null ? netObj.transform.position : GetCellCenterWorld(cell);
        if (isChest && (netObj == null || !netObj.IsSpawned ||
            !TrySpillChest(netObj.GetComponent<Chest>(), data.itemId.ToString(), dropPos))) return;

        _placedStructures.RemoveAt(listIndex);
        if (netObj != null)
        {
            _serverSpawnedObjects.Remove(cell);
            if (netObj.IsSpawned)
            {
                netObj.Despawn(true);
            }
            else
            {
                Destroy(netObj.gameObject);
            }
        }

        if (!isChest) DropItemForStructure(data.itemId.ToString(), dropPos);
        // [SFX-HOOK] Broadcast structure reclaim SFX to all clients on live removal.
        PlayStructureSfxClientRpc(false, dropPos);
    }

    private static bool TrySpillChest(Chest chest, string itemId, Vector3 position)
    {
        var spawner = ItemDropSpawner.Instance;
        if (chest == null || chest.IsRetired || chest.Inventory == null || spawner == null || string.IsNullOrEmpty(itemId)) return false;

        var drops = new List<NetworkInventorySlotData>(chest.Inventory.Capacity + 1);
        var bridge = chest.GetComponent<ChestNetworkBehaviour>();
        bool networked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (networked)
        {
            if (bridge == null || !bridge.TryBeginBreak(drops)) return false;
        }
        else
        {
            foreach (InventorySlot slot in chest.Inventory.Slots)
            {
                if (slot != null && !slot.IsEmpty()) drops.Add(new NetworkInventorySlotData(slot.ItemData.ItemID, slot.Amount));
            }
        }

        drops.Add(new NetworkInventorySlotData(itemId, 1));
        if (!spawner.TrySpawnChestSpill(drops, position))
        {
            if (networked) bridge.CancelBreak();
            return false;
        }
        chest.RetirePlacement();
        return true;
    }

    [ClientRpc]
    private void PlayStructureSfxClientRpc(bool isPlace, Vector3 worldPos)
    {
        SFXManager.Instance?.PlayWorld(isPlace ? SFXId.PlaceStructure : SFXId.ReclaimStructure, worldPos);
    }

    private bool PlaceStructureLocally(Vector3Int cell, ItemData itemData, Tilemap fallbackTileMap)
    {
        Tilemap tileMap = ResolveGroundTileMap(fallbackTileMap);
        GameObject prefab = ResolvePrefab(itemData);
        if (prefab == null)
        {
            Debug.LogWarning($"[PlaceableNetworkBridge] No prefab configured for local placement of '{itemData.ItemID}'.");
            return false;
        }

        Vector3 spawnPos = tileMap != null ? tileMap.GetCellCenterWorld(cell) : new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
        spawnPos.z = 0f;

        GameObject spawnedGo = Instantiate(prefab, spawnPos, Quaternion.identity);
        PlaceableStructure structure = spawnedGo.GetComponent<PlaceableStructure>();
        if (structure == null)
        {
            structure = spawnedGo.AddComponent<PlaceableStructure>();
        }
        structure.InitializeStructure(itemData.PlaceableType, itemData.ItemID, cell);
        if (itemData.PlaceableType == PlaceableStructureType.Chest)
        {
            Chest chest = spawnedGo.GetComponent<Chest>();
            if (chest == null)
            {
                Destroy(spawnedGo);
                return false;
            }
            chest.InitializePlacement(Guid.NewGuid().ToString("N"), false);
            ChestStorage.Store(chest);
        }
        _localStructures[cell] = structure;
        // [SFX-HOOK] Play structure placement sound once in solo mode.
        SFXManager.Instance?.PlayWorld(SFXId.PlaceStructure, spawnPos);
        return true;
    }

    private void OnPlacedStructuresChanged(NetworkListEvent<NetworkPlacedStructureData> changeEvent)
    {
        if (IsServer) return;

        if (changeEvent.Type == NetworkListEvent<NetworkPlacedStructureData>.EventType.Add ||
            changeEvent.Type == NetworkListEvent<NetworkPlacedStructureData>.EventType.Insert ||
            changeEvent.Type == NetworkListEvent<NetworkPlacedStructureData>.EventType.Value)
        {
            ApplyMetadataToSpawnedClientObject(changeEvent.Value);
        }
        else if (changeEvent.Type == NetworkListEvent<NetworkPlacedStructureData>.EventType.Full)
        {
            for (int i = 0; i < _placedStructures.Count; i++)
            {
                ApplyMetadataToSpawnedClientObject(_placedStructures[i]);
            }
        }
    }

    private static void ApplyMetadataToSpawnedClientObject(NetworkPlacedStructureData data)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return;
        if (!NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(data.networkObjectId, out NetworkObject netObj) || netObj == null)
        {
            return;
        }

        PlaceableStructure structure = netObj.GetComponent<PlaceableStructure>();
        if (structure == null)
        {
            structure = netObj.gameObject.AddComponent<PlaceableStructure>();
        }
        structure.InitializeStructure(data.StructureType, data.itemId.ToString(), data.Cell);
    }

    private int FindPlacedStructureIndex(Vector3Int cell)
    {
        for (int i = 0; i < _placedStructures.Count; i++)
        {
            if (_placedStructures[i].x == cell.x && _placedStructures[i].y == cell.y)
            {
                return i;
            }
        }
        return -1;
    }

    private GameObject ResolvePrefab(ItemData itemData)
    {
        if (itemData == null) return null;

        switch (itemData.PlaceableType)
        {
            case PlaceableStructureType.Bed:
                if (_bedNetworkPrefab != null) return _bedNetworkPrefab;
                break;
            case PlaceableStructureType.Chest:
                if (_chestNetworkPrefab != null) return _chestNetworkPrefab;
                break;
            case PlaceableStructureType.CraftingTable:
                if (_craftingTableNetworkPrefab != null) return _craftingTableNetworkPrefab;
                break;
        }

        for (int i = 0; i < _customPlaceables.Count; i++)
        {
            if (string.Equals(_customPlaceables[i].itemId, itemData.ItemID, StringComparison.OrdinalIgnoreCase) &&
                _customPlaceables[i].networkPrefab != null)
            {
                return _customPlaceables[i].networkPrefab;
            }
        }

        return itemData.PlaceablePrefab;
    }

    private Tilemap ResolveGroundTileMap(Tilemap fallback = null)
    {
        if (_groundTileMap != null) return _groundTileMap;
        if (fallback != null)
        {
            _groundTileMap = fallback;
            return _groundTileMap;
        }

        FarmInputController localFarmInput = PlayerNetworkAvatar.LocalInstance?.FarmInputController;
        if (localFarmInput != null && localFarmInput.GroundTileMap != null)
        {
            _groundTileMap = localFarmInput.GroundTileMap;
            return _groundTileMap;
        }

        FarmInputController farmInput = FindFirstObjectByType<FarmInputController>(FindObjectsInactive.Exclude)
            ?? FindFirstObjectByType<FarmInputController>(FindObjectsInactive.Include);
        if (farmInput != null && farmInput.GroundTileMap != null)
        {
            _groundTileMap = farmInput.GroundTileMap;
        }
        return _groundTileMap;
    }

    private Vector3 GetCellCenterWorld(Vector3Int cell)
    {
        Tilemap tileMap = ResolveGroundTileMap();
        if (tileMap != null)
        {
            return tileMap.GetCellCenterWorld(cell);
        }
        return new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
    }

    private bool IsWithinReach(Vector3 playerWorldPos, Vector3Int targetCell)
    {
        Tilemap tileMap = ResolveGroundTileMap();
        Vector3Int playerCell = tileMap != null
            ? tileMap.WorldToCell(playerWorldPos)
            : Vector3Int.FloorToInt(playerWorldPos);

        Vector3Int delta = targetCell - playerCell;
        return delta != Vector3Int.zero &&
               Mathf.Abs(delta.x) <= _maxReachCells &&
               Mathf.Abs(delta.y) <= _maxReachCells;
    }

    private static bool TryGetPlayerAvatar(ulong clientId, out PlayerNetworkAvatar avatar)
    {
        avatar = null;
        if (NetworkManager.Singleton == null) return false;
        if (!NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out NetworkClient client) || client.PlayerObject == null)
        {
            return false;
        }

        avatar = client.PlayerObject.GetComponent<PlayerNetworkAvatar>();
        return avatar != null;
    }

    private static void DropItemForStructure(string itemId, Vector3 dropPos)
    {
        if (string.IsNullOrEmpty(itemId) || ItemDatabase.Instance == null || ItemDropSpawner.Instance == null) return;
        ItemData itemData = ItemDatabase.Instance.GetItemById(itemId);
        if (itemData != null)
        {
            dropPos.z = 0f;
            ItemDropSpawner.Instance.SpawnDrop(itemData, 1, dropPos);
        }
    }
}
