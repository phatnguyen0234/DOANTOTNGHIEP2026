using System;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Network-serializable state for a scene-placed Tree node.
/// </summary>
public struct NetworkTreeNodeData : INetworkSerializable, IEquatable<NetworkTreeNodeData>
{
    public int x;
    public int y;
    public int currentDamage;
    public bool isFelled;

    public Vector3Int Position => new Vector3Int(x, y, 0);

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref x);
        serializer.SerializeValue(ref y);
        serializer.SerializeValue(ref currentDamage);
        serializer.SerializeValue(ref isFelled);
    }

    public bool Equals(NetworkTreeNodeData other)
    {
        return x == other.x && y == other.y && currentDamage == other.currentDamage && isFelled == other.isFelled;
    }

    public override bool Equals(object obj) => obj is NetworkTreeNodeData other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(x, y, currentDamage, isFelled);
    public static bool operator ==(NetworkTreeNodeData left, NetworkTreeNodeData right) => left.Equals(right);
    public static bool operator !=(NetworkTreeNodeData left, NetworkTreeNodeData right) => !left.Equals(right);
}

/// <summary>
/// Network-serializable state for a scene-placed Rock node.
/// </summary>
public struct NetworkRockNodeData : INetworkSerializable, IEquatable<NetworkRockNodeData>
{
    public int x;
    public int y;
    public bool isDestroyed;

    public Vector3Int Position => new Vector3Int(x, y, 0);

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref x);
        serializer.SerializeValue(ref y);
        serializer.SerializeValue(ref isDestroyed);
    }

    public bool Equals(NetworkRockNodeData other)
    {
        return x == other.x && y == other.y && isDestroyed == other.isDestroyed;
    }

    public override bool Equals(object obj) => obj is NetworkRockNodeData other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(x, y, isDestroyed);
    public static bool operator ==(NetworkRockNodeData left, NetworkRockNodeData right) => left.Equals(right);
    public static bool operator !=(NetworkRockNodeData left, NetworkRockNodeData right) => !left.Equals(right);
}

/// <summary>
/// Server-authoritative network bridge for shared destructible world resource nodes (Trees & Rocks).
/// Ensures chopped trees and broken rocks disappear on all clients (including late-joiners)
/// and spawn shared drops exactly once on the Server.
/// </summary>
public class WorldResourceNetworkBridge : NetworkBehaviour
{
    public static WorldResourceNetworkBridge Instance { get; private set; }

    [Header("Scene References")]
    [Tooltip("Reference to the scene SoilManager (auto-resolved if empty).")]
    [SerializeField] private SoilManager _soilManager;

    private readonly NetworkList<NetworkTreeNodeData> _treeNodes = new NetworkList<NetworkTreeNodeData>();
    private readonly NetworkList<NetworkRockNodeData> _rockNodes = new NetworkList<NetworkRockNodeData>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ResolveSoilManager();
        _treeNodes.OnListChanged += OnTreeNodesChanged;
        _rockNodes.OnListChanged += OnRockNodesChanged;
    }

    public override void OnDestroy()
    {
        _treeNodes.OnListChanged -= OnTreeNodesChanged;
        _rockNodes.OnListChanged -= OnRockNodesChanged;
        if (Instance == this)
        {
            Instance = null;
        }
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        ResolveSoilManager();
        EnsureNodesRegistered();

        if (IsServer)
        {
            SyncAllFromSoilManager();
        }
        else
        {
            HydrateAllFromNetworkLists();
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

    private void EnsureNodesRegistered()
    {
        if (_soilManager == null) return;
        if (_soilManager.treeCells.Count == 0)
        {
            _soilManager.ReBuildTree();
        }
        if (_soilManager.rockCells.Count == 0)
        {
            _soilManager.ReBuildRock();
        }
    }

    // ==================== PUBLIC CLIENT REQUEST API ====================

    public void RequestHitTree(Vector3Int treeCell, int damage = 35)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[WorldResourceNetworkBridge] RequestHitTree ignored because bridge is not spawned.");
            return;
        }
        HitTreeServerRpc(treeCell.x, treeCell.y, Mathf.Max(1, damage));
    }

    public void RequestHitRock(Vector3Int rockCell, int damage = 1)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[WorldResourceNetworkBridge] RequestHitRock ignored because bridge is not spawned.");
            return;
        }
        HitRockServerRpc(rockCell.x, rockCell.y, Mathf.Max(1, damage));
    }

    // ==================== SERVER RPCS ====================

    [ServerRpc(RequireOwnership = false)]
    private void HitTreeServerRpc(int x, int y, int damage = 35, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        EnsureNodesRegistered();
        if (_soilManager == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (!_soilManager.treeCells.TryGetValue(pos, out Tree tree) || tree == null || tree.IsFelled)
        {
            return;
        }

        Vector3 target = tree.GetDropPosition();
        if (!TryResolveResourceActor(rpcParams.Receive.SenderClientId, tree, target, ToolType.Axe, out var player, out _))
            return;

        tree.Hit(player.gameObject, Mathf.Clamp(damage, 1, tree.MaxHp));
        _soilManager.OnHit(pos, tree);
        PlayResourceSwingClientRpc(player, true, target, 1f);

        if (tree.IsFelled)
        {
            _soilManager.treeCells.Remove(pos);
        }
        else
        {
            PlayTreeHitClientRpc(x, y);
        }

        UpsertTreeNode(pos, tree.currentDamage, tree.IsFelled);
    }

    [ServerRpc(RequireOwnership = false)]
    private void HitRockServerRpc(int x, int y, int damage = 1, ServerRpcParams rpcParams = default)
    {
        ResolveSoilManager();
        EnsureNodesRegistered();
        if (_soilManager == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (!_soilManager.rockCells.TryGetValue(pos, out Rock rock) || rock == null || rock.IsBroken)
        {
            return;
        }

        Vector3 target = rock.GetDropPosition();
        if (!TryResolveResourceActor(rpcParams.Receive.SenderClientId, rock, target, ToolType.Pickaxe, out var player, out var tool))
            return;

        var profile = MiningStatResolver.Resolve(tool, player.GetComponent<CharacterStats>());
        rock.Hit(player.gameObject, tool, profile.ToolTier, Mathf.Clamp(damage, 1, rock.MaxHp), profile.Luck, profile.MiningYieldBonus);
        PlayResourceSwingClientRpc(player, false, target, profile.AnimationSpeed);
        // Multi-hit rocks (mine ores) stay registered until the final hit breaks them.
        if (!rock.IsBroken)
        {
            PlayRockHitClientRpc(x, y);
            return;
        }
        _soilManager.OnHitRock(pos);
        _soilManager.rockCells.Remove(pos);

        UpsertRockNode(pos, true);
    }

    [ClientRpc]
    private void PlayTreeHitClientRpc(int x, int y)
    {
        if (IsServer) return;
        ResolveSoilManager();
        if (_soilManager == null) return;

        Vector3Int pos = new Vector3Int(x, y, 0);
        if (_soilManager.treeCells.TryGetValue(pos, out Tree tree) && tree != null)
        {
            tree.PlayHitFeedback();
        }
    }

    [ClientRpc]
    private void PlayRockHitClientRpc(int x, int y)
    {
        if (IsServer || _soilManager == null) return;
        if (_soilManager.rockCells.TryGetValue(new Vector3Int(x, y, 0), out Rock rock) && rock != null)
            rock.PlayHitShake();
    }

    [ClientRpc]
    private void PlayResourceSwingClientRpc(NetworkObjectReference actor, bool isAxe, Vector3 target, float speed)
    {
        if (actor.TryGet(out var player, NetworkManager) && player.TryGetComponent(out PlayerMovement movement))
            movement.PlayRemoteResourceSwing(isAxe, target, speed);
    }

    // ==================== SERVER HELPERS ====================

    private bool TryResolveResourceActor(ulong senderClientId, Component node, Vector3 target, ToolType expectedTool,
        out NetworkObject player, out ItemData tool)
    {
        player = null;
        tool = null;
        if (node.gameObject.scene != gameObject.scene ||
            !NetworkManager.ConnectedClients.TryGetValue(senderClientId, out var client) || client.PlayerObject == null)
            return false;

        player = client.PlayerObject;
        // The largest authored pattern covers 7 by 7 cells around an adjacent target cell.
        const float maxSwingReach = 7f;
        if (((Vector2)(player.transform.position - target)).sqrMagnitude > maxSwingReach * maxSwingReach ||
            !player.TryGetComponent(out InventoryNetworkBridge inventory))
            return false;

        var slot = inventory.GetSlotData(inventory.SelectedHotbarSlot);
        if (slot.IsEmpty) return false;
        tool = ItemDatabase.Instance?.GetItemById(slot.itemId.ToString());
        return tool != null && tool.ToolType == expectedTool;
    }

    private void SyncAllFromSoilManager()
    {
        if (!IsServer || _soilManager == null || _soilManager.currentFarmData == null) return;

        _treeNodes.Clear();
        foreach (TreeCell cell in _soilManager.currentFarmData.treeCells)
        {
            if (cell == null) continue;
            _treeNodes.Add(new NetworkTreeNodeData
            {
                x = cell.position.x,
                y = cell.position.y,
                currentDamage = cell.currentDamage,
                isFelled = cell.isFelled
            });
        }

        _rockNodes.Clear();
        foreach (RockCell cell in _soilManager.currentFarmData.rockCells)
        {
            if (cell == null) continue;
            _rockNodes.Add(new NetworkRockNodeData
            {
                x = cell.position.x,
                y = cell.position.y,
                isDestroyed = cell.isDestroyed
            });
        }
    }

    private void UpsertTreeNode(Vector3Int pos, int currentDamage, bool isFelled)
    {
        NetworkTreeNodeData data = new NetworkTreeNodeData
        {
            x = pos.x,
            y = pos.y,
            currentDamage = currentDamage,
            isFelled = isFelled
        };

        for (int i = 0; i < _treeNodes.Count; i++)
        {
            if (_treeNodes[i].x == pos.x && _treeNodes[i].y == pos.y)
            {
                _treeNodes[i] = data;
                return;
            }
        }
        _treeNodes.Add(data);
    }

    private void UpsertRockNode(Vector3Int pos, bool isDestroyed)
    {
        NetworkRockNodeData data = new NetworkRockNodeData
        {
            x = pos.x,
            y = pos.y,
            isDestroyed = isDestroyed
        };

        for (int i = 0; i < _rockNodes.Count; i++)
        {
            if (_rockNodes[i].x == pos.x && _rockNodes[i].y == pos.y)
            {
                _rockNodes[i] = data;
                return;
            }
        }
        _rockNodes.Add(data);
    }

    // ==================== CLIENT REPLICATION ====================

    private void OnTreeNodesChanged(NetworkListEvent<NetworkTreeNodeData> changeEvent)
    {
        if (IsServer) return;
        if (changeEvent.Type == NetworkListEvent<NetworkTreeNodeData>.EventType.Add ||
            changeEvent.Type == NetworkListEvent<NetworkTreeNodeData>.EventType.Insert ||
            changeEvent.Type == NetworkListEvent<NetworkTreeNodeData>.EventType.Value)
        {
            ApplyTreeNodeToLocal(changeEvent.Value, playSfx: true);
        }
        else if (changeEvent.Type == NetworkListEvent<NetworkTreeNodeData>.EventType.Full)
        {
            HydrateAllFromNetworkLists();
        }
    }

    private void OnRockNodesChanged(NetworkListEvent<NetworkRockNodeData> changeEvent)
    {
        if (IsServer) return;
        if (changeEvent.Type == NetworkListEvent<NetworkRockNodeData>.EventType.Add ||
            changeEvent.Type == NetworkListEvent<NetworkRockNodeData>.EventType.Insert ||
            changeEvent.Type == NetworkListEvent<NetworkRockNodeData>.EventType.Value)
        {
            ApplyRockNodeToLocal(changeEvent.Value, playSfx: true);
        }
        else if (changeEvent.Type == NetworkListEvent<NetworkRockNodeData>.EventType.Full)
        {
            HydrateAllFromNetworkLists();
        }
    }

    private void HydrateAllFromNetworkLists()
    {
        if (IsServer) return;

        for (int i = 0; i < _treeNodes.Count; i++)
        {
            ApplyTreeNodeToLocal(_treeNodes[i], playSfx: false);
        }
        for (int i = 0; i < _rockNodes.Count; i++)
        {
            ApplyRockNodeToLocal(_rockNodes[i], playSfx: false);
        }
    }

    private void ApplyTreeNodeToLocal(NetworkTreeNodeData node, bool playSfx = false)
    {
        ResolveSoilManager();
        EnsureNodesRegistered();
        if (_soilManager == null) return;

        Vector3Int pos = node.Position;
        if (_soilManager.treeCells.TryGetValue(pos, out Tree tree) && tree != null)
        {
            bool newlyFelled = node.isFelled && !tree.IsFelled;
            tree.Init(node.currentDamage, node.isFelled, playFellFeedback: playSfx && newlyFelled);
            _soilManager.OnHit(pos, tree);
            if (node.isFelled)
            {
                if (playSfx && newlyFelled)
                {
                    // [SFX-HOOK] Client playback for replicated tree fall.
                    SFXManager.Instance?.PlayWorld(SFXId.TreeFall, tree.transform.position);
                }
                _soilManager.treeCells.Remove(pos);
            }
        }
    }

    private void ApplyRockNodeToLocal(NetworkRockNodeData node, bool playSfx = false)
    {
        ResolveSoilManager();
        EnsureNodesRegistered();
        if (_soilManager == null) return;

        Vector3Int pos = node.Position;
        if (node.isDestroyed && _soilManager.rockCells.TryGetValue(pos, out Rock rock) && rock != null)
        {
            bool newlyBroken = !rock.IsBroken;
            if (playSfx && newlyBroken)
            {
                // [SFX-HOOK] Client playback for replicated rock break.
                SFXManager.Instance?.PlayWorld(SFXId.RockBreak, rock.transform.position);
            }
            rock.Init(true);
            _soilManager.OnHitRock(pos);
            _soilManager.rockCells.Remove(pos);
        }
    }
}
