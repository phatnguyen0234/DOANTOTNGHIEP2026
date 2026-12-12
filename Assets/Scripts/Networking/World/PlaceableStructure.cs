using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Attached to any placed structure (Bed, Chest, CraftingTable, etc.) to provide unified
/// grid cell tracking, interaction routing, and Play Solo / Multiplayer compatibility.
/// </summary>
public class PlaceableStructure : MonoBehaviour, IInteractable
{
    [Header("Structure Configuration")]
    [Tooltip("Logical type of this placed structure (routes interaction to Chest, CraftingScreen, or Sleep Vote).")]
    [SerializeField] private PlaceableStructureType structureType = PlaceableStructureType.None;

    [Tooltip("ItemData.ItemID returned when this structure is removed with a Pickaxe.")]
    [SerializeField] private string sourceItemId = "";

    [Tooltip("Maximum distance from which a player can interact with this structure.")]
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.5f;

    private Vector3Int _gridCell;
    private bool _hasGridCell;

    public PlaceableStructureType StructureType => structureType;
    public string SourceItemId => sourceItemId;
    public Vector3Int GridCell => _gridCell;
    public bool HasGridCell => _hasGridCell;

    public string InteractionPrompt => structureType switch
    {
        PlaceableStructureType.Bed => "Sleep (Vote)",
        PlaceableStructureType.Chest => "Open Chest",
        PlaceableStructureType.CraftingTable => "Open Crafting Table",
        _ => "Interact"
    };

    /// <summary>
    /// Initializes grid cell and item metadata after placement or network replication.
    /// </summary>
    public void InitializeStructure(PlaceableStructureType type, string itemId, Vector3Int cell)
    {
        if (type != PlaceableStructureType.None)
        {
            structureType = type;
        }

        if (!string.IsNullOrEmpty(itemId))
        {
            sourceItemId = itemId;
        }

        _gridCell = cell;
        _hasGridCell = true;
    }

    public bool CanInteract(GameObject interactor)
    {
        if (interactor == null) return false;
        // [MP-HOOK] BF-12: a bed with a Bed sleep zone works like the house bed (walk into the zone), not through E / right-click.
        if (structureType == PlaceableStructureType.Bed && GetComponentInChildren<Bed>(true) != null) return false;

        if (structureType == PlaceableStructureType.Chest)
        {
            Chest chest = GetComponent<Chest>();
            if (chest != null)
            {
                return chest.CanInteract(interactor);
            }
        }

        return Vector2.Distance(interactor.transform.position, transform.position) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;

        switch (structureType)
        {
            case PlaceableStructureType.Chest:
                Chest chest = GetComponent<Chest>();
                if (chest != null)
                {
                    chest.Interact(interactor);
                }
                break;

            case PlaceableStructureType.CraftingTable:
                OpenCraftingUI(interactor);
                break;

            case PlaceableStructureType.Bed:
                TriggerSleepOrVote();
                break;
        }
    }

    private void OpenCraftingUI(GameObject interactor)
    {
        CraftingTable table = GetComponent<CraftingTable>();
        if (table != null)
        {
            table.Interact(interactor);
            return;
        }

        if (BlitzyUI.UIManager.Instance != null)
        {
            if (CraftingScreen.Instance != null && CraftingScreen.Instance.IsOpen)
            {
                BlitzyUI.UIManager.Instance.QueuePopTo(BlitzyUI.ScreenIds.Crafting, include: true);
                Inventory localInv = ResolveLocalPlayerInventory();
                if (localInv != null && localInv.IsBagOpen)
                {
                    localInv.CloseBag();
                }
            }
            else
            {
                BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.Crafting);
                Inventory localInv = ResolveLocalPlayerInventory();
                if (localInv != null && !localInv.IsBagOpen)
                {
                    localInv.OpenBag();
                }
            }
        }
    }

    private static Inventory ResolveLocalPlayerInventory()
    {
        Inventory netInv = PlayerNetworkAvatar.GetLocalPlayerInventory();
        if (netInv != null) return netInv;
        return Inventory.Instance;
    }

    private static void TriggerSleepOrVote()
    {
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked)
        {
            TimeManagerNetworkBridge timeBridge = TimeManagerNetworkBridge.Instance != null
                ? TimeManagerNetworkBridge.Instance
                : Object.FindFirstObjectByType<TimeManagerNetworkBridge>();

            if (timeBridge != null && timeBridge.IsSpawned)
            {
                timeBridge.RequestSleepVote();
                return;
            }
        }

        TimeManager.GoToSleep();
    }

    private void OnDestroy()
    {
        if (_hasGridCell)
        {
            PlaceableNetworkBridge.UnregisterLocalStructure(_gridCell, this);
        }
    }
}
