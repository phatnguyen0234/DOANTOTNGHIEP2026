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
/// Server-authoritative network bridge for ShopNPC daily seed rotation sync (S4-T2).
/// Replicates each ShopNPC's rotation seed and season to all clients so daily stock and prices match.
/// </summary>
public class ShopNetworkBridge : NetworkBehaviour
{
    public static ShopNetworkBridge Instance { get; private set; }

    private readonly NetworkList<NetworkShopRotationData> _shopRotations = new NetworkList<NetworkShopRotationData>();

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
        }
    }

    public override void OnNetworkDespawn()
    {
        _shopRotations.OnListChanged -= OnShopRotationsChanged;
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
}
