using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Shares the appearance of a player's tamed animals without transferring ranch ownership.</summary>
public class RanchVisibilityNetworkBridge : NetworkBehaviour
{
    internal struct AnimalView : INetworkSerializable, IEquatable<AnimalView>
    {
        public int RecordId;
        public FixedString64Bytes SpeciesId;
        public FixedString64Bytes HouseId;
        public int Variant;
        public Vector2 Position;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref RecordId);
            serializer.SerializeValue(ref SpeciesId);
            serializer.SerializeValue(ref HouseId);
            serializer.SerializeValue(ref Variant);
            serializer.SerializeValue(ref Position);
        }

        public bool Equals(AnimalView other) => RecordId == other.RecordId;
    }

    private readonly NetworkList<AnimalView> animals = new NetworkList<AnimalView>();
    private readonly Dictionary<int, FarmAnimal> views = new Dictionary<int, FarmAnimal>();
    private RanchManager boundRanch;
    private bool viewsDirty;

    public override void OnNetworkSpawn()
    {
        animals.OnListChanged += OnAnimalsChanged;
        viewsDirty = true;
    }

    public override void OnNetworkDespawn()
    {
        animals.OnListChanged -= OnAnimalsChanged;
        ClearViews();
        boundRanch = null;
    }

    private void LateUpdate()
    {
        if (!IsSpawned || !LocalAreaTransition.ShouldUseLocalAreas()) return;
        RanchManager ranch = RanchManager.Instance;
        if (ranch == null || !ranch.HasInitializedAnimals) return;

        if (boundRanch != ranch)
        {
            boundRanch = ranch;
            ClearViews();
            viewsDirty = true;
            if (IsOwner)
            {
                foreach (AnimalRecord record in ranch.TamedAnimals)
                    PublishLocalAnimal(record);
            }
        }

        if (!IsOwner && viewsDirty)
        {
            viewsDirty = false;
            foreach (AnimalView view in animals)
                ShowAnimal(ranch, view);
            RemoveStaleViews();
        }
    }

    // [MP-HOOK] BF-19: an animal taken out of its owner's ranch (sold or carried) leaves the shared list.
    internal static void UnpublishLocalAnimal(int recordId)
    {
        var avatar = PlayerNetworkAvatar.LocalInstance;
        if (avatar == null || !LocalAreaTransition.ShouldUseLocalAreas() ||
            !avatar.TryGetComponent(out RanchVisibilityNetworkBridge bridge) || !bridge.IsSpawned || !bridge.IsOwner)
            return;

        bridge.UnpublishAnimalServerRpc(recordId);
    }

    [ServerRpc]
    private void UnpublishAnimalServerRpc(int recordId)
    {
        for (int i = animals.Count - 1; i >= 0; i--)
        {
            if (animals[i].RecordId == recordId) animals.RemoveAt(i);
        }
    }

    // BF-19: destroy local copies whose record is no longer in the network list.
    private void RemoveStaleViews()
    {
        var listed = new HashSet<int>();
        foreach (AnimalView view in animals) listed.Add(view.RecordId);

        var stale = new List<int>();
        foreach (KeyValuePair<int, FarmAnimal> pair in views)
        {
            if (!listed.Contains(pair.Key)) stale.Add(pair.Key);
        }
        foreach (int id in stale)
        {
            if (views[id] != null) Destroy(views[id].gameObject);
            views.Remove(id);
        }
    }

    internal static void PublishLocalAnimal(AnimalRecord record)
    {
        var avatar = PlayerNetworkAvatar.LocalInstance;
        if (avatar == null || !LocalAreaTransition.ShouldUseLocalAreas() ||
            !avatar.TryGetComponent(out RanchVisibilityNetworkBridge bridge) || !bridge.IsSpawned || !bridge.IsOwner)
            return;

        bridge.PublishAnimalServerRpc(new AnimalView
        {
            RecordId = record.id,
            SpeciesId = new FixedString64Bytes(record.speciesId),
            HouseId = new FixedString64Bytes(record.houseId),
            Variant = record.variant,
            Position = record.position
        });
    }

    [ServerRpc]
    private void PublishAnimalServerRpc(AnimalView view)
    {
        var ranch = RanchManager.Instance;
        if (view.RecordId <= 0 || ranch == null || !TryResolve(ranch, view, out _, out var house)) return;

        int assignedToHouse = 0;
        foreach (AnimalView existing in animals)
        {
            if (existing.RecordId == view.RecordId) return;
            if (existing.HouseId == view.HouseId) assignedToHouse++;
        }

        if (assignedToHouse < house.Capacity) animals.Add(view);
    }

    private void OnAnimalsChanged(NetworkListEvent<AnimalView> change)
    {
        viewsDirty = true;
    }

    private void ShowAnimal(RanchManager ranch, AnimalView view)
    {
        if ((views.TryGetValue(view.RecordId, out var existing) && existing != null) || ranch.AnimalPrefab == null ||
            !TryResolve(ranch, view, out var species, out var house))
            return;

        FarmAnimal visual = Instantiate(ranch.AnimalPrefab, view.Position, Quaternion.identity, ranch.transform);
        visual.enabled = false;
        foreach (Collider2D collider in visual.GetComponentsInChildren<Collider2D>())
            collider.enabled = false;

        var motor = visual.GetComponent<AnimalMotor>();
        motor.Setup(species.FramesFor(view.Variant, true), species.framesPerSecond, species.moveSpeed, species.colliderRadius);
        motor.SetArea(house.PenRect);
        views[view.RecordId] = visual;
    }

    private static bool TryResolve(RanchManager ranch, AnimalView view, out AnimalSpecies species, out AnimalHouse house)
    {
        species = ranch.FindSpecies(view.SpeciesId.ToString());
        house = ranch.FindHouse(view.HouseId.ToString());
        return species != null && species.IsTamable && house != null && house.Home == species.home &&
            view.Variant >= 0 && view.Variant < species.variants.Length && house.PenRect.Contains(view.Position);
    }

    private void ClearViews()
    {
        foreach (FarmAnimal view in views.Values)
        {
            if (view == null) continue;
            view.gameObject.SetActive(false);
            Destroy(view.gameObject);
        }
        views.Clear();
    }
}
