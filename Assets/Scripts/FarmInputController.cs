using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using System;
using Unity.Netcode;

[RequireComponent(typeof(ToolAreaRippleEffect))]
public class FarmInputController : MonoBehaviour
{
    public static int LastPlacementFrame { get; private set; } = -1;

    private bool _wasShowingHighlight;
    [Header("Tilemaps & Grid")]
    [SerializeField] private Tilemap groundTileMap;
    [SerializeField] private Tilemap highlightTileMap;
    [Tooltip("Optional water Tilemap used to prevent tilling water tiles.")]
    [SerializeField] private Tilemap waterTileMap;
    [SerializeField] private TileBase greenTile;
    [SerializeField] private TileBase redTile;
    [Tooltip("Post-click Tilemap ripple highlight component (auto-added if unassigned).")]
    [SerializeField] private ToolAreaRippleEffect areaRippleEffect;

    [Header("Entities & Camera")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private PlayerMovement playerMovement;
    [SerializeField] private Transform player;

    [Header("Crop Settings")]
    [SerializeField] private GameObject cropPrefab;
    [SerializeField] private CropData cropData;
    [SerializeField] private CropTile cropTile;

    [Header("Inventory & Hotbar")]
    [SerializeField] private Inventory inventory;
    [SerializeField] private HotbarController hotbarController;
    [SerializeField] private LayerMask treeMask;
    [Tooltip("Layer mask for bushes cuttable by the Sickle (defaults to 'Bush' layer if 0).")]
    [SerializeField] private LayerMask bushMask;
    [Tooltip("Layer mask for water surfaces that cannot be tilled (defaults to 'Water' layer if 0).")]
    [SerializeField] private LayerMask waterMask;
    [Tooltip("List of tool configuration databases (e.g. HoeConfigDatabase, AxeConfigDatabase).")]
    [SerializeField] private List<ToolConfigDatabase> toolConfigDatabases = new List<ToolConfigDatabase>();

    private readonly List<Vector3Int> targetCellsHoe = new List<Vector3Int>();
    private readonly List<Vector3Int> targetCellsWater = new List<Vector3Int>();
    private readonly List<Vector3Int> targetCellsSickle = new List<Vector3Int>();
    private readonly List<Vector3Int> _areaCellsBuffer = new List<Vector3Int>();
    private readonly List<Vector3Int> _rippleFootprintBuffer = new List<Vector3Int>();
    private readonly HashSet<Vector3Int> _rippleValidBuffer = new HashSet<Vector3Int>();
    private float pendingHoeStaminaCost = 2f;
    private float pendingWaterStaminaCost = 2f;
    private float pendingAxeStaminaCost = 4f;
    private float pendingPickaxeStaminaCost = 4f;
    private float pendingSickleStaminaCost = 2f;
    private int pendingSickleDamage = 50;
    private List<Vector3Int> pendingShovelCells;
    public bool isWatering = false;
    public float PendingHoeStaminaCost => pendingHoeStaminaCost;
    public float PendingWaterStaminaCost => pendingWaterStaminaCost;
    public float PendingAxeStaminaCost => pendingAxeStaminaCost;
    public float PendingPickaxeStaminaCost => pendingPickaxeStaminaCost;
    public float PendingSickleStaminaCost => pendingSickleStaminaCost;


    public FarmTool CurrentTool { get; private set; } = FarmTool.None;
    public Tilemap GroundTileMap => groundTileMap;
    private bool isFertilizeMode = false;
    private FertilizerType fertilizer = FertilizerType.None;

    #region Unity Lifecycle

    private void Reset()
    {
        if (areaRippleEffect == null)
        {
            areaRippleEffect = GetComponent<ToolAreaRippleEffect>();
        }
    }

    private void OnValidate()
    {
        if (areaRippleEffect == null)
        {
            areaRippleEffect = GetComponent<ToolAreaRippleEffect>();
        }
    }

    private void Awake()
    {
        ResolveDependencies();
        EnsureAreaRippleEffect();
    }

    private void EnsureAreaRippleEffect()
    {
        if (areaRippleEffect == null)
        {
            areaRippleEffect = GetComponent<ToolAreaRippleEffect>();
            if (areaRippleEffect == null)
            {
                areaRippleEffect = gameObject.AddComponent<ToolAreaRippleEffect>();
            }
        }
        areaRippleEffect.Initialize(highlightTileMap, greenTile);
    }

    private void TriggerToolRipple(
        ToolConfigDatabase matchedDatabase,
        Vector3Int originCell,
        IReadOnlyList<Vector3Int> matrixCells,
        Vector2 swingDirection,
        HashSet<Vector3Int> validCells,
        RipplePatternMode toolTypeDefault)
    {
        if (areaRippleEffect == null)
        {
            EnsureAreaRippleEffect();
        }
        if (areaRippleEffect == null || matrixCells == null || matrixCells.Count == 0) return;

        RipplePatternMode pattern = matchedDatabase != null ? matchedDatabase.RipplePattern : toolTypeDefault;
        SweepDirection direction = matchedDatabase != null ? matchedDatabase.SpiralDirection : SweepDirection.CounterClockwise;
        areaRippleEffect.PlayRipple(originCell, matrixCells, swingDirection, pattern, direction, validCells);
    }

    private void Start()
    {
        ResolveDependencies();
        SubscribeEvents();
        UpdateCurrentTool();
    }

    private void OnEnable()
    {
        ResolveDependencies();
        SubscribeEvents();
        UpdateCurrentTool();
    }

    private void OnDisable()
    {
        CancelShovelSwing();
        UnsubscribeEvents();
    }

    private void Update()
    {
        // [MP-HOOK] Skip input and dependency resolution while waiting for a session.
        if (!GameplayInputGate.IsSessionActive)
        {
            ClearInputHighlight();
            return;
        }

        bool isNetworked = Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening;
        if (playerMovement == null || !playerMovement.gameObject.activeInHierarchy ||
            (isNetworked && playerMovement != PlayerNetworkAvatar.LocalInstance?.PlayerMovement) ||
            player == null || !player.gameObject.activeInHierarchy || player != playerMovement.transform ||
            mainCamera == null ||
            (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory && inventory != Inventory.Instance))
        {
            ResolveDependencies();
        }
        if (!CanProcessLocalInput()) return;
        if (player == null || !player.gameObject.activeInHierarchy || mainCamera == null) return;
        // [MP-HOOK] BF-13: farm tools do nothing inside a co-op area (house / store / mine), same as Play Solo where this scene is unloaded.
        if (LocalAreaTransition.IsInArea) return;

        SelectTool();

        bool isPointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool isBagOpen = inventory != null && inventory.IsBagOpen;
        bool canReadInput = GameplayInputGate.CanRead;
        bool showSeedHighlight = canReadInput && CurrentTool == FarmTool.Seed && !isPointerOverUI && !isBagOpen;
        bool showPlaceableHighlight = canReadInput && IsHoldingPlaceableItem() && !isPointerOverUI && !isBagOpen;

        if (showSeedHighlight)
        {
            HighLight();
            _wasShowingHighlight = true;
        }
        // [MP-HOOK] Highlight and handle Right-Click placement when holding a placeable structure item.
        if (showPlaceableHighlight)
        {
            HighlightPlaceable();
            _wasShowingHighlight = true;
            if (Input.GetMouseButtonDown(1))
            {
                TryPlaceStructureAtMouse();
                return;
            }
        }
        if (!showSeedHighlight && !showPlaceableHighlight) ClearInputHighlight();
        if (!canReadInput || playerMovement.isUsingShovel) return;

        if (CurrentTool == FarmTool.fishingRod || (FishingController.Instance != null && FishingController.Instance.IsFishing))
        {
            HandleFishingInput(isPointerOverUI, isBagOpen);
        }
        else
        {
            Use();
        }
    }


    #endregion

    private void ClearInputHighlight()
    {
        if (!_wasShowingHighlight) return;
        if (highlightTileMap != null) highlightTileMap.ClearAllTiles();
        _wasShowingHighlight = false;
    }

    #region Dependency Resolution & Tool Selection

    private void SubscribeEvents()
    {
        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
            hotbarController.OnSelectedSlotChanged += HandleSelectedSlotChanged;
        }
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= HandleInventoryChanged;
            inventory.OnInventoryChanged += HandleInventoryChanged;
        }
    }

    private void UnsubscribeEvents()
    {
        if (hotbarController != null)
        {
            hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
        }
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= HandleInventoryChanged;
        }
    }

    private void ResolveDependencies()
    {
        bool isNetworked = Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening;

        if (Inventory.Instance != null && Inventory.Instance.IsPlayerInventory)
        {
            if (inventory != Inventory.Instance)
            {
                if (inventory != null)
                {
                    inventory.OnInventoryChanged -= HandleInventoryChanged;
                }
                inventory = Inventory.Instance;
                if (isActiveAndEnabled)
                {
                    inventory.OnInventoryChanged -= HandleInventoryChanged;
                    inventory.OnInventoryChanged += HandleInventoryChanged;
                }
            }
        }
        else if (inventory == null)
        {
            inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
        }

        if (hotbarController == null)
        {
            hotbarController = FindFirstObjectByType<HotbarController>(FindObjectsInactive.Include);
            if (hotbarController != null && isActiveAndEnabled)
            {
                hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
                hotbarController.OnSelectedSlotChanged += HandleSelectedSlotChanged;
            }
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        if (isNetworked)
        {
            playerMovement = PlayerNetworkAvatar.LocalInstance?.PlayerMovement;
            player = playerMovement != null ? playerMovement.transform : null;
            return;
        }

        if (playerMovement == null || !playerMovement.gameObject.activeInHierarchy)
        {
            playerMovement = FindFirstObjectByType<PlayerMovement>(FindObjectsInactive.Include);
        }

        player = playerMovement != null ? playerMovement.transform : null;
    }

    private bool CanProcessLocalInput()
    {
        // [MP-HOOK] Animation completions can finish in the active session while a text field has focus.
        if (!GameplayInputGate.IsSessionActive) return false;

        bool isNetworked = Unity.Netcode.NetworkManager.Singleton != null &&
            Unity.Netcode.NetworkManager.Singleton.IsListening;
        if (playerMovement == null || !playerMovement.gameObject.activeInHierarchy)
        {
            ResolveDependencies();
        }

        if (!isNetworked)
        {
            return playerMovement != null && playerMovement.gameObject.activeInHierarchy;
        }

        NetworkObject avatarNetObj = playerMovement != null
            ? playerMovement.GetComponentInParent<NetworkObject>()
            : null;
        return avatarNetObj != null && avatarNetObj.IsSpawned && avatarNetObj.IsOwner;
    }

    private void HandleSelectedSlotChanged(int slotIndex)
    {
        UpdateCurrentTool();
    }

    private void HandleInventoryChanged()
    {
        UpdateCurrentTool();
    }

    // Tự động đồng bộ CurrentTool dựa theo ItemData hiện tại trong ô Hotbar đang chọn
    public void SelectTool()
    {
        UpdateCurrentTool();
    }

    public void UpdateCurrentTool()
    {
        if (hotbarController == null)
        {
            hotbarController = FindFirstObjectByType<HotbarController>(FindObjectsInactive.Include);
        }

        InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
        if (activeSlot == null || activeSlot.IsEmpty() || activeSlot.ItemData == null)
        {
            CurrentTool = FarmTool.None;
            return;
        }

        ItemData item = activeSlot.ItemData;

        if (item.ToolType == ToolType.Hoe)
        {
            CurrentTool = FarmTool.Hoe;
        }
        else if (item.ToolType == ToolType.WateringCan)
        {
            CurrentTool = FarmTool.Water;
        }
        else if (item.ItemType == ItemType.Seed || item.ToolType == ToolType.SeedBag)
        {
            CurrentTool = FarmTool.Seed;
        }
        else if (item.ToolType == ToolType.Harvest)
        {
            CurrentTool = FarmTool.Harvest;
        }
        else if (item.ToolType == ToolType.Axe)
        {
            CurrentTool = FarmTool.Axe;
        }
        else if (item.ToolType == ToolType.Pickaxe)
        {
            CurrentTool = FarmTool.Pickaxe;
        }
        else if (item.ToolType == ToolType.fishingRod)
        {
            CurrentTool = FarmTool.fishingRod;
        }
        else if (item.ToolType == ToolType.FertilizerBag)
        {
            CurrentTool = FarmTool.Fertilizer;
            fertilizer = item.FertilizerType;
        }
        else if (item.ToolType == ToolType.sickle)
        {
            CurrentTool = FarmTool.Sickle;
        }
        else if(item.ToolType == ToolType.Shovel)
        {
            CurrentTool = FarmTool.Shovel;
        }
        else
        {
            CurrentTool = FarmTool.None;
        }
    }

    private void HandleFishingInput(bool isPointerOverUI, bool isBagOpen)
    {
        if (isPointerOverUI || isBagOpen) return;

        FishingController fc = FishingController.Instance;
        if (fc == null) return;

        // [Hủy nạp lực]: Cho phép click chuột phải để hủy tích lực nếu không muốn câu nữa
        if (fc.CurrentState == FishingState.Charging && Input.GetMouseButtonDown(1))
        {
            fc.CancelFishing("Người chơi hủy nạp lực câu.");
            return;
        }

        // [Chờ cá cắn / Cá cắn câu]: click trái = giật cần khi cá cắn (hoặc thu cần sớm nếu cá chưa cắn),
        // click phải = thu cần hủy lượt câu
        if (fc.CurrentState == FishingState.WaitingForBite || fc.CurrentState == FishingState.FishBite)
        {
            if (Input.GetMouseButtonDown(1))
            {
                fc.CancelFishing("Người chơi thu cần.");
            }
            else if (Input.GetMouseButtonDown(0))
            {
                fc.OnInteractAction();
            }
            return;
        }

        if (!Input.GetMouseButtonDown(0)) return;

        // [Click Lần 2]: Đang nạp lực trên đầu -> Nhấn tiếp để chốt lực, quăng phao và ẩn thanh lực!
        if (fc.CurrentState == FishingState.Charging)
        {
            fc.ReleaseCast();
            return;
        }

        // Đang trong quá trình chờ 1s hoặc đang hiện popup kết quả -> Không nhận click mới
        if (fc.IsFishing)
        {
            return;
        }

        // [Click Lần 1]: Đang ở trạng thái Idle và người chơi click chuột theo hướng muốn câu
        if (fc.CurrentState == FishingState.Idle)
        {
            Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
            mouseWorld.z = 0f;

            InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
            FishingRodData rodData = activeSlot != null && activeSlot.ItemData != null ? activeSlot.ItemData.RodData : null;

            bool started = fc.StartFishingTowards((Vector2)mouseWorld, rodData);
            if (!started)
            {
                Debug.Log("[FarmInputController] Không thể bắt đầu nạp lực câu cá!");
            }
        }
    }

    #endregion

    #region Actions & Execution

    public void Use()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        if (!Input.GetMouseButtonDown(0))
        {
            //Debug.Log("CLick chuột trái không được nhấn");
            return;
        }

        // Bỏ qua nếu click chuột trên UI (ví dụ ô Hotbar, Túi đồ)
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        // Bỏ qua nếu túi đồ đang mở
        if (inventory != null && inventory.IsBagOpen) return;

        if (mainCamera == null || player == null || playerMovement == null || playerMovement.isUsingShovel) return;

        Debug.Log(CurrentTool);
        switch (CurrentTool)
        {
            case FarmTool.Hoe:
                Hoe();
                break;
            case FarmTool.Seed:
                Seed();
                break;
            case FarmTool.Water:
                Water();
                break;
            case FarmTool.Harvest:
                Harvest();
                break;
            case FarmTool.Axe:
                Axe();
                break;
            case FarmTool.Pickaxe:
                Pickaxe();
                break;
            case FarmTool.Sickle:
                Sickle();
                break;
            case FarmTool.Shovel:
                Shovel();
                break;
            case FarmTool.Fertilizer:
                Fertilizer();
                break;
            case FarmTool.None:
                // Nếu tay không hoặc vật phẩm không phải công cụ canh tác, cho phép click thu hoạch cây chín
                TryHarvestAtMouse();
                break;
        }
    }

    private bool CanShovel(Vector3Int pos)
    {
        SoilManager soil = SoilManager.Instance;
        return soil != null && soil.currentFarmData != null && soil.IsTilled(pos);
    }

    private void Shovel()
    {
        if (groundTileMap == null || LocalAreaTransition.IsInArea || playerMovement.isUsingShovel) return;
        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;

        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        var cells = new List<Vector3Int>();
        ResolveToolCells(toolConfig, originCell, swingDirection, cells);
        cells.RemoveAll(cell => !CanShovel(cell));
        if (cells.Count == 0 || !playerMovement.TryUseShovel(swingDirection, this)) return;

        // Keep the start-of-swing targets independent of hotbar changes and other tools' buffers.
        pendingShovelCells = cells;
        TriggerToolRipple(matchedDb, originCell, cells, swingDirection, null, RipplePatternMode.RadialExpand);
    }

    private bool CanSickle(Vector3Int cell)
    {
        return SoilManager.Instance.IsWithered(cell);
    }

    private void Sickle()
    {
        if (playerMovement.isUsingSickle) return;

        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;
        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        ResolveToolCells(toolConfig, originCell, swingDirection, targetCellsSickle);

        LayerMask resolvedBushMask = bushMask.value != 0 ? bushMask : LayerMask.GetMask("Bush");
        _rippleValidBuffer.Clear();

        for (int i = 0; i < targetCellsSickle.Count; i++)
        {
            Vector3Int cell = targetCellsSickle[i];
            if (CanSickle(cell) || HasBushAtCell(cell, resolvedBushMask))
            {
                _rippleValidBuffer.Add(cell);
            }
        }

        if (_rippleValidBuffer.Count == 0)
        {
            targetCellsSickle.Clear();
            return;
        }

        pendingSickleStaminaCost = toolConfig != null ? toolConfig.StaminaCost : 2f;
        pendingSickleDamage = toolConfig != null && toolConfig.ResourceDamage > 0 ? toolConfig.ResourceDamage : 50;
        TriggerToolRipple(matchedDb, originCell, targetCellsSickle, swingDirection, _rippleValidBuffer, RipplePatternMode.SpiralSweep);
        playerMovement.TryUseSickle(swingDirection);
    }

    public void OnCompleteSickle()
    {
        if (!CanProcessLocalInput()) return;
        if (targetCellsSickle.Count == 0) return;

        LayerMask resolvedBushMask = bushMask.value != 0 ? bushMask : LayerMask.GetMask("Bush");
        HashSet<Collider2D> hitBushes = new HashSet<Collider2D>();

        bool useNetworkSoil = TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge);
        for (int i = 0; i < targetCellsSickle.Count; i++)
        {
            Vector3Int cell = targetCellsSickle[i];
            if (CanSickle(cell))
            {
                if (useNetworkSoil)
                {
                    bridge?.RequestClearCropTile(cell);
                }
                else
                {
                    SoilManager.Instance.ClearCropTile(cell);
                }
            }

            if (resolvedBushMask.value != 0)
            {
                Vector3 cellCenter = groundTileMap.GetCellCenterWorld(cell);
                Vector2 boxSize = new Vector2(groundTileMap.cellSize.x * 0.9f, groundTileMap.cellSize.y * 0.9f);
                Collider2D[] hits = Physics2D.OverlapBoxAll(cellCenter, boxSize, 0f, resolvedBushMask);
                for (int h = 0; h < hits.Length; h++)
                {
                    Collider2D col = hits[h];
                    if (col == null || !hitBushes.Add(col)) continue;

                    Bush bush = col.GetComponentInParent<Bush>();
                    if (bush != null)
                    {
                        bush.TakeDamage(pendingSickleDamage, player != null ? player.gameObject : null);
                    }
                    else
                    {
                        Destroy(col.gameObject);
                    }
                }
            }
        }

        targetCellsSickle.Clear();
    }

    private bool HasBushAtCell(Vector3Int cell, LayerMask resolvedBushMask)
    {
        if (resolvedBushMask.value == 0) return false;
        Vector3 cellCenter = groundTileMap.GetCellCenterWorld(cell);
        Vector2 boxSize = new Vector2(groundTileMap.cellSize.x * 0.9f, groundTileMap.cellSize.y * 0.9f);
        return Physics2D.OverlapBox(cellCenter, boxSize, 0f, resolvedBushMask) != null;
    }
    public bool CanPlant(Vector3Int cell)
    {
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = cell - playerCell;
        bool isInRange = CheckDistance(distance);

        bool isSoil = SoilManager.Instance.IsTilled(cell);
        return isInRange && isSoil;
    }

    public void HighLight()
    {
        Vector3 mouWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouWorld.z = 0f;
        Vector3Int mouCell = groundTileMap.WorldToCell(mouWorld);
        highlightTileMap.ClearAllTiles();

        if (CanPlant(mouCell))
        {
            highlightTileMap.SetTile(mouCell, greenTile);
        }
        else
        {
            highlightTileMap.SetTile(mouCell, redTile);
        }
    }

    private bool TryGetActiveToolConfig(out ToolConfigEntry config, out ToolConfigDatabase matchedDatabase)
    {
        config = null;
        matchedDatabase = null;
        InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
        ItemData activeItem = activeSlot != null && !activeSlot.IsEmpty() ? activeSlot.ItemData : null;
        if (activeItem == null) return false;

        if (toolConfigDatabases != null && toolConfigDatabases.Count > 0)
        {
            string expectedTag = activeItem.ToolType.ToString();

            // Pass 1: Prioritize databases whose ConfigTag matches the item's ToolType.
            for (int i = 0; i < toolConfigDatabases.Count; i++)
            {
                ToolConfigDatabase db = toolConfigDatabases[i];
                if (db == null || string.IsNullOrWhiteSpace(db.ConfigTag)) continue;
                if (!string.Equals(db.ConfigTag, expectedTag, StringComparison.OrdinalIgnoreCase)) continue;
                if (db.TryGetConfig(activeItem, out config))
                {
                    matchedDatabase = db;
                    return true;
                }
            }

            // Pass 2: Fallback across all remaining assigned databases.
            for (int i = 0; i < toolConfigDatabases.Count; i++)
            {
                ToolConfigDatabase db = toolConfigDatabases[i];
                if (db != null && db.TryGetConfig(activeItem, out config))
                {
                    matchedDatabase = db;
                    return true;
                }
            }

            return false;
        }

        ToolConfigDatabase fallbackDb = ToolConfigDatabase.Instance;
        if (fallbackDb != null && fallbackDb.TryGetConfig(activeItem, out config))
        {
            matchedDatabase = fallbackDb;
            return true;
        }

        return false;
    }

    private bool IsWaterCell(Vector3Int cell)
    {
        if (groundTileMap == null) return false;

        Vector3 cellCenter = groundTileMap.GetCellCenterWorld(cell);

        if (waterTileMap != null && waterTileMap.HasTile(waterTileMap.WorldToCell(cellCenter)))
        {
            return true;
        }

        Vector2 boxSize = new Vector2(groundTileMap.cellSize.x * 0.85f, groundTileMap.cellSize.y * 0.85f);
        LayerMask resolvedWaterMask = waterMask.value != 0 ? waterMask : LayerMask.GetMask("Water");
        if (resolvedWaterMask.value != 0 && Physics2D.OverlapBox(cellCenter, boxSize, 0f, resolvedWaterMask) != null)
        {
            return true;
        }

        Collider2D[] hits = Physics2D.OverlapBoxAll(cellCenter, boxSize, 0f);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D col = hits[i];
            if (col == null) continue;
            if (col.CompareTag("Water") || col.gameObject.name.IndexOf("water", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool CanTillCell(Vector3Int cell)
    {
        if (groundTileMap == null || groundTileMap.GetTile(cell) == null) return false;
        if (PlaceableNetworkBridge.IsStructureAtCell(cell)) return false;
        if (IsWaterCell(cell)) return false;
        // [MP-HOOK] BF-17: rocks, bushes and trees (scene-placed or generated decor) must be cleared before tilling.
        if (HasObstacleAtCell(groundTileMap.GetCellCenterWorld(cell))) return false;
        return true;
    }

    // [MP-HOOK] BF-17: an unbroken Rock, an uncut Bush or a solid Tree collider covers the cell center.
    private static bool HasObstacleAtCell(Vector3 cellCenter)
    {
        Collider2D[] hits = Physics2D.OverlapPointAll(cellCenter);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider2D col = hits[i];
            if (col == null) continue;

            Rock rock = col.GetComponentInParent<Rock>();
            if (rock != null && !rock.IsBroken) return true;

            Bush bush = col.GetComponentInParent<Bush>();
            if (bush != null && !bush.IsCut) return true;

            if (!col.isTrigger && col.GetComponentInParent<Tree>() != null) return true;
        }
        return false;
    }

    private bool TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)
    {
        Vector3 posWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        posWorld.z = 0f;
        Vector3Int posCell = groundTileMap.WorldToCell(posWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = posCell - playerCell;

        if (!CheckDistance(distance))
        {
            originCell = default;
            swingDirection = Vector2.zero;
            return false;
        }

        originCell = posCell;
        swingDirection = (Vector2)(posWorld - player.transform.position);
        return true;
    }

    private static void ResolveToolCells(
        ToolConfigEntry toolConfig,
        Vector3Int originCell,
        Vector2 swingDirection,
        List<Vector3Int> results)
    {
        if (toolConfig == null || toolConfig.IsSingleCenterTile())
        {
            results.Clear();
            results.Add(originCell);
            return;
        }

        toolConfig.GetTargetCells(originCell, swingDirection, results);
    }

    private void Hoe()
    {
        if (playerMovement.isUsingHoe) return;

        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;
        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        ResolveToolCells(toolConfig, originCell, swingDirection, targetCellsHoe);

        _rippleFootprintBuffer.Clear();
        _rippleFootprintBuffer.AddRange(targetCellsHoe);
        _rippleValidBuffer.Clear();

        // Exclude cells that have no ground tile, are water, or are occupied by structures.
        for (int i = targetCellsHoe.Count - 1; i >= 0; i--)
        {
            Vector3Int cell = targetCellsHoe[i];
            if (!CanTillCell(cell))
            {
                targetCellsHoe.RemoveAt(i);
            }
            else
            {
                _rippleValidBuffer.Add(cell);
            }
        }

        if (targetCellsHoe.Count == 0) return;

        float staminaCost = toolConfig != null ? toolConfig.StaminaCost : 2f;
        if (playerMovement.TryUseHoe(swingDirection))
        {
            pendingHoeStaminaCost = staminaCost;
            TriggerToolRipple(matchedDb, originCell, _rippleFootprintBuffer, swingDirection, _rippleValidBuffer, RipplePatternMode.RadialExpand);
        }
        else
        {
            targetCellsHoe.Clear();
        }
    }

    public void Seed()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
        if (activeSlot == null || activeSlot.IsEmpty() || activeSlot.ItemData == null)
        {
            CurrentTool = FarmTool.None;
            return;
        }

        ItemData seedItem = activeSlot.ItemData;
        if (seedItem.ItemType != ItemType.Seed && seedItem.ToolType != ToolType.SeedBag)
        {
            return;
        }

        Vector3 mouWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouWorld.z = 0f;
        Vector3Int mouCell = groundTileMap.WorldToCell(mouWorld);

        if (CanPlant(mouCell))
        {
            CropData toPlant = seedItem.CropData != null ? seedItem.CropData : cropData;
            if (toPlant == null)
            {
                return;
            }

            // [MP-HOOK] Route crop planting to server in multiplayer; skip local instantiation.
            if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
            {
                if (bridge == null) return;
                bridge.RequestPlant(mouCell, toPlant.id);
            }
            else
            {
                Vector3 mouseCenter = groundTileMap.GetCellCenterWorld(mouCell);
                GameObject crop = Instantiate(cropPrefab, mouseCenter, Quaternion.identity);

                CropTile tile = crop.GetComponent<CropTile>();
                if (tile != null)
                {
                    tile.Init(toPlant);
                }
                else
                {
                    SpriteRenderer sr = crop.GetComponent<SpriteRenderer>();
                    if (sr != null && toPlant.stageSprites != null && toPlant.stageSprites.Length > 0)
                    {
                        sr.sprite = toPlant.stageSprites[0];
                    }
                }

                SoilManager.Instance.PlantCrop(mouCell, toPlant, tile);
            }
            // [SFX-HOOK] Play planting sound after valid seed placement.
            SFXManager.Instance?.PlayWorldNetworked(SFXId.Plant, groundTileMap.GetCellCenterWorld(mouCell));
            // Trừ 1 hạt giống từ ô Hotbar đang chọn
            if (inventory != null && hotbarController != null)
            {
                inventory.RemoveItemFromSlot(hotbarController.SelectedSlotIndex, 1);
            }
            else
            {
                activeSlot.RemoveAmount(1);
            }

            // Nếu đã gieo hết hạt trong slot, cập nhật lại CurrentTool và xóa ô viền sáng
            if (activeSlot.IsEmpty())
            {
                UpdateCurrentTool();
                highlightTileMap.ClearAllTiles();
            }
        }
    }

    public void Water()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        if (isWatering) return;

        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;
        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        ResolveToolCells(toolConfig, originCell, swingDirection, targetCellsWater);

        _rippleFootprintBuffer.Clear();
        _rippleFootprintBuffer.AddRange(targetCellsWater);
        _rippleValidBuffer.Clear();

        for (int i = targetCellsWater.Count - 1; i >= 0; i--)
        {
            Vector3Int cell = targetCellsWater[i];
            if (!SoilManager.Instance.CanWater(cell))
            {
                targetCellsWater.RemoveAt(i);
            }
            else
            {
                _rippleValidBuffer.Add(cell);
            }
        }

        if (targetCellsWater.Count == 0) return;

        isWatering = true;
        pendingWaterStaminaCost = toolConfig != null ? toolConfig.StaminaCost : 2f;
        TriggerToolRipple(matchedDb, originCell, _rippleFootprintBuffer, swingDirection, _rippleValidBuffer, RipplePatternMode.RadialExpand);
        playerMovement.UsingWater(swingDirection);
    }

    public void Harvest()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        TryHarvestAtMouse();
    }

    private bool TryHarvestAtMouse()
    {
        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0;
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = mouseCell - playerCell;
        if(!CheckDistance(distance))
        {
            return false;
        }
        FarmCell cell = SoilManager.Instance.currentFarmData.GetCell(mouseCell);
        if (cell != null && cell.state == FarmCellState.ReadyToHarvest)
        {
            ActManager.instance.Action(QuestType.Harvest);
            CropQuality harvestQuality = QualityCalculator.DetermineQuality(cell.fertilizer);

            if (harvestQuality >= CropQuality.Silver)
            {
                ActManager.instance.Action(QuestType.HarvestSilver);
            }
            // [MP-HOOK] Route crop harvest and drop spawning to server in multiplayer.
            if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
            {
                if (bridge != null)
                {
                    bridge.RequestHarvest(mouseCell);
                    // [SFX-HOOK] Play harvest feedback for confirmed ready-to-harvest cell.
                    SFXManager.Instance?.PlayWorldNetworked(SFXId.Harvest, groundTileMap.GetCellCenterWorld(mouseCell));
                    return true;
                }
                return false;
            }

            if (SoilManager.Instance.farmCells.TryGetValue(mouseCell, out CropTile crop) && crop != null)
            {
                    float luck = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.Luck) : 0f;
                    float harvestBonusChance = CharacterStats.Instance != null ? Mathf.Clamp01(CharacterStats.Instance.GetValue(StatType.HarvestBonusChance)) : 0f;

                    // 1. Ưu tiên kích hoạt rơi qua DropSystem nếu cây trồng có DropTable
                    if (crop.GetDropTable() != null)

                    {
                        DropContext context = new DropContext(
                            source: crop.gameObject,
                            player: player != null ? player.gameObject : gameObject,
                            tool: null,
                            toolLevel: 1,
                            dropMultiplier: 1f,
                            luck: luck,
                            yieldBonusChance: harvestBonusChance
                        );
                        DropSystem.TriggerDrop(crop, context);
                    }
                    // 2. Fallback: Rơi theo harvestItem đơn lẻ qua ItemDropSpawner (hoặc thêm vào túi)
                    else if (crop.CropData != null && crop.CropData.harvestItem != null)
                    {
                        int amount = Mathf.Max(1, crop.CropData.harvestAmount);
                        if (harvestBonusChance > 0f && UnityEngine.Random.value < harvestBonusChance)
                        {
                            amount += 1;
                        }
                        Vector3 harvestPos = crop.transform.position;

                        if (ItemDropSpawner.Instance != null)
                        {
                            ItemDropSpawner.Instance.SpawnDrop(crop.CropData.harvestItem, amount, harvestPos);
                        }
                        else if (inventory != null)
                        {
                            bool added = inventory.TryAddItem(crop.CropData.harvestItem, amount);
                            if (!added)
                            {
                                Debug.LogWarning($"[FarmInputController] Túi đồ đã đầy! Không thể thu hoạch {crop.CropData.harvestItem.ItemName}.");
                                return false;
                            }
                        }
                    }
                if (crop.Harvest())
                    {
                        cell.state = FarmCellState.Growing;
                    }
                    else
                    {
                        SoilManager.Instance.farmCells.Remove(mouseCell);
                        cell.state = FarmCellState.Tilled;
                        cell.cropId = null;
                        cell.growthDays = 0;

                        Destroy(crop.gameObject);
                    }

                    // [SFX-HOOK] Play harvest sound after crop is successfully harvested.
                    SFXManager.Instance?.PlayWorldNetworked(SFXId.Harvest, groundTileMap.GetCellCenterWorld(mouseCell));
                    return true;
            }
        } 
        return false;
    }

    private void Fertilizer()
    {
        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = mouseCell - playerCell;
        if (!CheckDistance(distance)) return;
        // [MP-HOOK] Route fertilizer application to server in multiplayer.
        // TODO(merge): consume the fertilizer item in multiplayer once the server confirms the application.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            if (bridge != null)
            {
                bridge.RequestApplyFertilizer(mouseCell, fertilizer);
                // [SFX-HOOK] Play fertilizer sound when valid tilled cell receives fertilizer.
                FarmCell targetCell = SoilManager.Instance?.currentFarmData?.GetCell(mouseCell);
                if (targetCell != null && targetCell.state == FarmCellState.Tilled && targetCell.fertilizer == FertilizerType.None)
                {
                    SFXManager.Instance?.PlayWorldNetworked(SFXId.Fertilizer, groundTileMap.GetCellCenterWorld(mouseCell));
                }
            }
            return;
        }
        // Only consume 1 fertilizer from the selected hotbar slot when applied successfully (tilled cell without fertilizer)
        if (SoilManager.Instance.ApplyFertilizer(mouseCell, fertilizer))
        {
            // [SFX-HOOK] Play fertilizer sound after successful application.
            SFXManager.Instance?.PlayWorldNetworked(SFXId.Fertilizer, groundTileMap.GetCellCenterWorld(mouseCell));
            if (hotbarController != null)
            {
                hotbarController.ConsumeSelected(1);
            }
        }
    }

    public void Axe()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        if (playerMovement.isUsingAxe) return;

        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;
        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        ResolveToolCells(toolConfig, originCell, swingDirection, _areaCellsBuffer);

        List<Tree> matchedTrees = new List<Tree>();
        HashSet<Tree> seenTrees = new HashSet<Tree>();
        _rippleValidBuffer.Clear();
        Vector2 boxSize = new Vector2(groundTileMap.cellSize.x * 0.9f, groundTileMap.cellSize.y * 0.9f);

        for (int i = 0; i < _areaCellsBuffer.Count; i++)
        {
            Vector3Int cell = _areaCellsBuffer[i];
            if (SoilManager.Instance.treeCells.TryGetValue(cell, out Tree registeredTree) &&
                registeredTree != null && !registeredTree.IsFelled)
            {
                _rippleValidBuffer.Add(cell);
                if (seenTrees.Add(registeredTree))
                {
                    matchedTrees.Add(registeredTree);
                }
            }

            if (treeMask.value != 0)
            {
                Vector3 cellCenter = groundTileMap.GetCellCenterWorld(cell);
                Collider2D[] hits = Physics2D.OverlapBoxAll(cellCenter, boxSize, 0f, treeMask);
                for (int h = 0; h < hits.Length; h++)
                {
                    Collider2D col = hits[h];
                    if (col == null || col.isTrigger) continue;

                    Tree hitTree = col.GetComponentInParent<Tree>();
                    if (hitTree != null && !hitTree.IsFelled)
                    {
                        _rippleValidBuffer.Add(cell);
                        if (seenTrees.Add(hitTree))
                        {
                            matchedTrees.Add(hitTree);
                        }
                    }
                }
            }
        }

        if (matchedTrees.Count == 0) return;

        pendingAxeStaminaCost = toolConfig != null ? toolConfig.StaminaCost : 4f;
        int axeDamage = toolConfig != null && toolConfig.ResourceDamage > 0 ? toolConfig.ResourceDamage : 35;

        TriggerToolRipple(matchedDb, originCell, _areaCellsBuffer, swingDirection, _rippleValidBuffer, RipplePatternMode.RadialExpand);
        playerMovement.UsingAxe(swingDirection, matchedTrees[0].transform.position);

        bool useNetwork = TryUseNetworkResourceBridge(out WorldResourceNetworkBridge bridge);
        for (int i = 0; i < matchedTrees.Count; i++)
        {
            Tree tree = matchedTrees[i];
            Vector3Int treecell = groundTileMap.WorldToCell(tree.transform.position);
            if (useNetwork)
            {
                bridge?.RequestHitTree(treecell, axeDamage);
            }
            else
            {
                tree.Hit(player.gameObject, axeDamage);
                SoilManager.Instance.OnHit(treecell, tree);
            }
        }
    }

    public void Pickaxe()
    {
        // [MP-HOOK] Guard direct gameplay action entry points.
        if (!GameplayInputGate.CanRead || !CanProcessLocalInput()) return;
        if (mainCamera == null || groundTileMap == null || player == null || playerMovement == null)
        {
            return;
        }

        if (playerMovement.isUsingPickaxe)
        {
            return;
        }

        if (!TryGetOriginAndDirection(out Vector3Int originCell, out Vector2 swingDirection)) return;
        TryGetActiveToolConfig(out ToolConfigEntry toolConfig, out ToolConfigDatabase matchedDb);
        ResolveToolCells(toolConfig, originCell, swingDirection, _areaCellsBuffer);

        List<Rock> matchedRocks = new List<Rock>();
        HashSet<Rock> seenRocks = new HashSet<Rock>();
        _rippleValidBuffer.Clear();
        LayerMask rockMask = LayerMask.GetMask("Rock");
        Vector2 boxSize = new Vector2(groundTileMap.cellSize.x * 0.9f, groundTileMap.cellSize.y * 0.9f);

        for (int i = 0; i < _areaCellsBuffer.Count; i++)
        {
            Vector3Int cell = _areaCellsBuffer[i];
            if (SoilManager.Instance != null && SoilManager.Instance.rockCells.TryGetValue(cell, out Rock rock))
            {
                if (rock == null || rock.IsBroken)
                {
                    SoilManager.Instance.rockCells.Remove(cell);
                }
                else
                {
                    _rippleValidBuffer.Add(cell);
                    if (seenRocks.Add(rock))
                    {
                        matchedRocks.Add(rock);
                    }
                }
            }

            if (rockMask.value != 0)
            {
                Vector3 cellCenter = groundTileMap.GetCellCenterWorld(cell);
                Collider2D[] hits = Physics2D.OverlapBoxAll(cellCenter, boxSize, 0f, rockMask);
                for (int h = 0; h < hits.Length; h++)
                {
                    Collider2D col = hits[h];
                    if (col == null || col.isTrigger) continue;

                    Rock hitRock = col.GetComponentInParent<Rock>();
                    if (hitRock != null && !hitRock.IsBroken)
                    {
                        _rippleValidBuffer.Add(cell);
                        if (seenRocks.Add(hitRock))
                        {
                            matchedRocks.Add(hitRock);
                        }
                    }
                }
            }
        }

        // [MP-HOOK] A chest under the cursor takes priority over rocks in the tool footprint.
        if (matchedRocks.Count > 0 && !PlaceableNetworkBridge.IsPlacedChestAtCell(originCell))
        {
            ItemData pickaxeItem = hotbarController != null && hotbarController.SelectedSlot != null && !hotbarController.SelectedSlot.IsEmpty()
                ? hotbarController.SelectedSlot.ItemData
                : null;
            // [MP-HOOK] Resolve the active owner's stats for farm mining.
            CharacterStats miningStats = playerMovement.GetComponent<CharacterStats>() ?? CharacterStats.Instance;
            ResolvedMiningProfile miningProfile = MiningStatResolver.Resolve(pickaxeItem, miningStats);

            pendingPickaxeStaminaCost = toolConfig != null ? toolConfig.StaminaCost : 4f;
            int pickaxeDamage = toolConfig != null && toolConfig.ResourceDamage > 0
                ? FoodEffectProvider.GetFarmMiningDamage(toolConfig.ResourceDamage, miningStats) // [MP-HOOK]
                : miningProfile.MiningDamage;

            TriggerToolRipple(matchedDb, originCell, _areaCellsBuffer, swingDirection, _rippleValidBuffer, RipplePatternMode.RadialExpand);
            playerMovement.UsingPickaxe(swingDirection, matchedRocks[0].transform.position, miningProfile.AnimationSpeed);

            bool useNetwork = TryUseNetworkResourceBridge(out WorldResourceNetworkBridge bridge);
            for (int i = 0; i < matchedRocks.Count; i++)
            {
                Rock rock = matchedRocks[i];
                Vector3Int rockcell = groundTileMap.WorldToCell(rock.transform.position);
                if (useNetwork)
                {
                    bridge?.RequestHitRock(rockcell, pickaxeDamage);
                }
                else
                {
                    rock.Hit(
                        player.gameObject,
                        pickaxeItem,
                        miningProfile.ToolTier,
                        pickaxeDamage,
                        miningProfile.Luck,
                        miningProfile.MiningYieldBonus);
                    if (rock == null || rock.IsBroken)
                    {
                        SoilManager.Instance?.OnHitRock(rockcell);
                    }
                }
            }
        }
        // [MP-HOOK] Allow Pickaxe to remove placed structures back into item drops.
        else if (PlaceableNetworkBridge.IsStructureAtCell(originCell))
        {
            Vector3 cellCenter = groundTileMap.GetCellCenterWorld(originCell);
            pendingPickaxeStaminaCost = toolConfig != null ? toolConfig.StaminaCost : 4f;
            _rippleValidBuffer.Clear();
            _rippleValidBuffer.Add(originCell);
            TriggerToolRipple(matchedDb, originCell, _areaCellsBuffer, swingDirection, _rippleValidBuffer, RipplePatternMode.RadialExpand);
            playerMovement.UsingPickaxe(swingDirection, cellCenter);
            PlaceableNetworkBridge bridge = PlaceableNetworkBridge.Instance != null
                ? PlaceableNetworkBridge.Instance
                : FindFirstObjectByType<PlaceableNetworkBridge>();
            bridge?.RequestRemoveStructure(originCell);
        }
    }

    public void OnWaterAnimationComplete()
    {
        if (!CanProcessLocalInput()) return;
        if (targetCellsWater.Count == 0)
        {
            isWatering = false;
            return;
        }

        // [MP-HOOK] Route watering to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            for (int i = 0; i < targetCellsWater.Count; i++)
            {
                bridge?.RequestWater(targetCellsWater[i]);
            }
            targetCellsWater.Clear();
            isWatering = false;
            return;
        }

        for (int i = 0; i < targetCellsWater.Count; i++)
        {
            SoilManager.Instance.WaterSoil(targetCellsWater[i]);
        }
        targetCellsWater.Clear();
        isWatering = false;
    }

    public void OnHoeAnimationComplete()
    {
        if (!CanProcessLocalInput()) return;
        if (targetCellsHoe.Count == 0) return;

        // [MP-HOOK] Route tilling to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            for (int i = 0; i < targetCellsHoe.Count; i++)
            {
                Vector3Int cell = targetCellsHoe[i];
                if (CanTillCell(cell))
                {
                    bridge?.RequestTill(cell);
                }
            }
            targetCellsHoe.Clear();
            return;
        }

        for (int i = 0; i < targetCellsHoe.Count; i++)
        {
            Vector3Int cell = targetCellsHoe[i];
            if (CanTillCell(cell))
            {
                SoilManager.Instance.Tilled(cell);
            }
        }
        targetCellsHoe.Clear();
    }

    private Vector3Int Offset(Vector2 direction)
    {
        if (Mathf.Abs(direction.x) >= Mathf.Abs(direction.y))
        {
            return direction.x > 0 ? Vector3Int.right : Vector3Int.left;
        }
        else
        {
            return direction.y > 0 ? Vector3Int.up : Vector3Int.down;
        }
    }

    private bool CheckDistance(Vector3Int distance)
    {
        return distance != Vector3Int.zero && Mathf.Abs(distance.x) <= 1 && Mathf.Abs(distance.y) <= 1;
    }

    internal void CancelShovelSwing()
    {
        pendingShovelCells = null;
    }

    internal bool OnShovelAnimationComplete(PlayerMovement swingOwner)
    {
        List<Vector3Int> cells = pendingShovelCells;
        CancelShovelSwing();
        if (cells == null || !isActiveAndEnabled || LocalAreaTransition.IsInArea ||
            !CanProcessLocalInput() || swingOwner != playerMovement) return false;

        // [MP-HOOK] Route soil clearing to server in multiplayer.
        bool useNetworkSoil = TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge);
        foreach (Vector3Int cell in cells)
        {
            if (!CanShovel(cell)) continue;

            if (useNetworkSoil)
            {
                bridge?.RequestClearSoil(cell);
            }
            else
            {
                SoilManager.Instance.ClearSoil(cell);
            }
        }
        return true;
    }

    // [MP-HOOK] Returns true when multiplayer is active; resolves SoilManagerNetworkBridge or logs a clear warning if missing/unspawned.
    private static bool TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge)
    {
        bridge = null;
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return false;
        }

        bridge = SoilManagerNetworkBridge.Instance != null
            ? SoilManagerNetworkBridge.Instance
            : FindFirstObjectByType<SoilManagerNetworkBridge>();

        if (bridge == null || !bridge.IsSpawned)
        {
            Debug.LogWarning("[FarmInputController] Multiplayer is active, but SoilManagerNetworkBridge is missing or not spawned! Attach SoilManagerNetworkBridge to NetworkSystems (with NetworkObject) in Main.unity.");
            bridge = null;
        }
        return true;
    }

    // [MP-HOOK] Returns true when multiplayer is active; resolves WorldResourceNetworkBridge or logs a clear warning if missing/unspawned.
    private static bool TryUseNetworkResourceBridge(out WorldResourceNetworkBridge bridge)
    {
        bridge = null;
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return false;
        }

        bridge = WorldResourceNetworkBridge.Instance != null
            ? WorldResourceNetworkBridge.Instance
            : FindFirstObjectByType<WorldResourceNetworkBridge>();

        if (bridge == null || !bridge.IsSpawned)
        {
            Debug.LogWarning("[FarmInputController] Multiplayer is active, but WorldResourceNetworkBridge is missing or not spawned! Attach WorldResourceNetworkBridge to NetworkSystems (with NetworkObject) in Main.unity.");
            bridge = null;
        }
        return true;
    }

    // [MP-HOOK] Checks whether the active hotbar slot holds a placeable structure item.
    public bool IsHoldingPlaceableItem()
    {
        InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
        return activeSlot != null && !activeSlot.IsEmpty() && activeSlot.ItemData != null && activeSlot.ItemData.IsPlaceable;
    }

    private void HighlightPlaceable()
    {
        if (highlightTileMap == null || groundTileMap == null || mainCamera == null || player == null) return;
        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.position);
        bool valid = CheckDistance(mouseCell - playerCell) && PlaceableNetworkBridge.CanPlaceAtCell(mouseCell);

        highlightTileMap.ClearAllTiles();
        highlightTileMap.SetTile(mouseCell, valid ? greenTile : redTile);
    }

    private void TryPlaceStructureAtMouse()
    {
        InventorySlot activeSlot = hotbarController != null ? hotbarController.SelectedSlot : null;
        if (activeSlot == null || activeSlot.IsEmpty() || activeSlot.ItemData == null || !activeSlot.ItemData.IsPlaceable) return;

        if (groundTileMap == null || mainCamera == null || player == null) return;

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.position);
        if (!CheckDistance(mouseCell - playerCell))
        {
            Debug.LogWarning($"[FarmInputController] Cannot place '{activeSlot.ItemData.ItemID}' at {mouseCell}: out of reach from {playerCell}.");
            // [SFX-HOOK] Play error sound on out-of-reach placement attempt.
            SFXManager.Instance?.PlayError();
            return;
        }
        if (!PlaceableNetworkBridge.CanPlaceAtCell(mouseCell))
        {
            Debug.LogWarning($"[FarmInputController] Cannot place '{activeSlot.ItemData.ItemID}' at {mouseCell}: cell is occupied.");
            // [SFX-HOOK] Play error sound on invalid/occupied placement attempt.
            SFXManager.Instance?.PlayError();
            return;
        }

        PlaceableNetworkBridge bridge = PlaceableNetworkBridge.Instance != null
            ? PlaceableNetworkBridge.Instance
            : FindFirstObjectByType<PlaceableNetworkBridge>();

        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked)
        {
            if (bridge == null || !bridge.IsSpawned)
            {
                Debug.LogWarning("[FarmInputController] Multiplayer is active, but PlaceableNetworkBridge is missing or not spawned! Attach PlaceableNetworkBridge to WorldNetworkBridges in Main.unity.");
                return;
            }
            LastPlacementFrame = Time.frameCount;
            bridge.RequestPlaceStructure(mouseCell, activeSlot.ItemData, groundTileMap);
            if (highlightTileMap != null) highlightTileMap.ClearAllTiles();
            _wasShowingHighlight = false;
            return;
        }

        if (bridge != null && bridge.RequestPlaceStructure(mouseCell, activeSlot.ItemData, groundTileMap))
        {
            LastPlacementFrame = Time.frameCount;
            if (inventory != null && hotbarController != null)
            {
                inventory.RemoveItemFromSlot(hotbarController.SelectedSlotIndex, 1);
            }
            else
            {
                activeSlot.RemoveAmount(1);
            }
            UpdateCurrentTool();
            if (highlightTileMap != null) highlightTileMap.ClearAllTiles();
            _wasShowingHighlight = false;
        }
    }

    #endregion
}