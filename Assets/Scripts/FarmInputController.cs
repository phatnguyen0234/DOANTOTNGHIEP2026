using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using System;
using Unity.Netcode;

public class FarmInputController : MonoBehaviour
{
    [Header("Tilemaps & Grid")]
    [SerializeField] private Tilemap groundTileMap;
    [SerializeField] private Tilemap highlightTileMap;
    [SerializeField] private TileBase greenTile;
    [SerializeField] private TileBase redTile;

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

    private Vector3Int targetCellHoe;
    private Vector3Int targetCellWater;
    private Vector3Int targetCellSickle;
    private Vector3Int targetCellShovel;
    public bool isWatering = false;


    public FarmTool CurrentTool { get; private set; } = FarmTool.None;
    public Tilemap GroundTileMap => groundTileMap;
    private bool isFertilizeMode = false;
    private FertilizerType fertilizer = FertilizerType.None;

    #region Unity Lifecycle

    private void Awake()
    {
        ResolveDependencies();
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
        UnsubscribeEvents();
    }

    private void Update()
    {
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

        SelectTool();

        bool isPointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool isBagOpen = inventory != null && inventory.IsBagOpen;

        if (CurrentTool == FarmTool.Seed && !isPointerOverUI && !isBagOpen)
        {
            HighLight();
        }
        // [MP-HOOK] Highlight and handle Right-Click placement when holding a placeable structure item.
        if (IsHoldingPlaceableItem() && !isPointerOverUI && !isBagOpen)
        {
            HighlightPlaceable();
            if (Input.GetMouseButtonDown(1))
            {
                TryPlaceStructureAtMouse();
                return;
            }
        }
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
        if (!CanProcessLocalInput()) return;
        if (!Input.GetMouseButtonDown(0))
        {
            //Debug.Log("CLick chuột trái không được nhấn");
            return;
        }

        // Bỏ qua nếu click chuột trên UI (ví dụ ô Hotbar, Túi đồ)
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        // Bỏ qua nếu túi đồ đang mở
        if (inventory != null && inventory.IsBagOpen) return;

        if (mainCamera == null || player == null || playerMovement == null) return;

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
        return SoilManager.Instance.IsTilled(pos);
        //TODO: goi soilmaanger.instance.IsTilled(pos)
    }
    private void Shovel()
    {
        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.position);
        Vector3Int distance = mouseCell - playerCell;
        targetCellShovel = CheckDistance(distance) ? mouseCell : playerCell + Offset(playerMovement.FacingDirection);
        Vector2 direction = CheckDistance(distance) ? (Vector2) (mouseWorld - player.position) : playerMovement.FacingDirection;
        if(CanShovel(targetCellShovel))
        {
            playerMovement.TryUseShovel(direction);
        }
    }

    private bool CanSickle(Vector3Int cell)
    {
        return SoilManager.Instance.IsWithered(cell);
    }

    private void Sickle()
    {
        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.position);
        Vector3Int distance = mouseCell - playerCell;
        targetCellSickle = CheckDistance(distance) ? mouseCell : playerCell + Offset(playerMovement.FacingDirection);
        Vector2 direction = CheckDistance(distance) ? (Vector2)(mouseWorld - player.position) : playerMovement.FacingDirection;
        if (CanSickle(targetCellSickle))
        {
            playerMovement.TryUseSickle(direction);
        }
    }

    public void OnCompleteSickle()
    {
        if (!CanProcessLocalInput()) return;
        // [MP-HOOK] Route sickle crop clearing to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            bridge?.RequestClearCropTile(targetCellSickle);
            return;
        }
        SoilManager.Instance.ClearCropTile(targetCellSickle);
        ActManager.instance.Action(QuestType.ClearWithered);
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

    private void Hoe()
    {
        Vector3 posWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        posWorld.z = 0f;
        Vector3Int posCell = groundTileMap.WorldToCell(posWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = posCell - playerCell;
        Vector2 disWorld = (Vector2)(posWorld - player.transform.position);

        if (CheckDistance(distance))
        {
            targetCellHoe = posCell;
            if (!PlaceableNetworkBridge.IsStructureAtCell(targetCellHoe))
            {
                playerMovement.TryUseHoe(disWorld);
            }
        }
        else
        {
            targetCellHoe = playerCell + Offset(playerMovement.FacingDirection); 
            if (!PlaceableNetworkBridge.IsStructureAtCell(targetCellHoe))
            {
                playerMovement.TryUseHoe(playerMovement.FacingDirection);
            }
        }
    }

    public void Seed()
    {
        if (!CanProcessLocalInput()) return;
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
        if (!CanProcessLocalInput()) return;
        if (isWatering) return;
        Vector3 posWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        posWorld.z = 0f;
        Vector3Int posCell = groundTileMap.WorldToCell(posWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = posCell - playerCell;
        Vector2 disWorld = (Vector2)(posWorld - player.transform.position);
        Vector3 targetWorldWater;
        if (CheckDistance(distance))
        {
            targetCellWater = posCell;
            targetWorldWater = groundTileMap.GetCellCenterWorld(targetCellWater);
        }
        else
        {
            targetCellWater = playerCell + Offset(playerMovement.FacingDirection);
            targetWorldWater = groundTileMap.GetCellCenterWorld(targetCellWater);
        }
        if (SoilManager.Instance.CanWater(targetCellWater))
        {
            isWatering = true;
            if (CheckDistance(distance)) playerMovement.UsingWater(disWorld);
            else playerMovement.UsingWater(playerMovement.FacingDirection);
        }
    }

    public void Harvest()
    {
        if (!CanProcessLocalInput()) return;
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
            // [MP-HOOK] Route crop harvest and drop spawning to server in multiplayer.
            if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
            {
                bridge?.RequestHarvest(mouseCell);
                return bridge != null;
            }

            if (SoilManager.Instance.farmCells.TryGetValue(mouseCell, out CropTile crop) && crop != null)
            {
                    ActManager.instance.Action(QuestType.Harvest);
                    CropQuality harvestQuality = QualityCalculator.DetermineQuality(cell.fertilizer);

                    if(harvestQuality >= CropQuality.Silver)
                    {
                        ActManager.instance.Action(QuestType.HarvestSilver);
                    }

                    Debug.Log("CropQuality " + harvestQuality);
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
            bridge?.RequestApplyFertilizer(mouseCell, fertilizer);
            return;
        }
        // Only consume 1 fertilizer from the selected hotbar slot when applied successfully (tilled cell without fertilizer)
        if (SoilManager.Instance.ApplyFertilizer(mouseCell, fertilizer) && hotbarController != null)
        {
            hotbarController.ConsumeSelected(1);
        }
    }

    public void Axe()
    {
        if (!CanProcessLocalInput()) return;
        Vector3 mousePos = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mousePos.z = 0;
        Vector3Int mouseCell = groundTileMap.WorldToCell(mousePos);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = mouseCell - playerCell;
        bool isRange = CheckDistance(distance);
        Collider2D hit = Physics2D.OverlapPoint(mousePos, treeMask);
        if(isRange && hit != null)
        {
                playerMovement.UsingAxe((Vector2)(mousePos - player.transform.position), hit.transform.position);
                Tree tree = hit.GetComponent<Tree>();
                if(tree == null) return;
                Vector3Int treecell = groundTileMap.WorldToCell(tree.transform.position);
                // [MP-HOOK] Route tree chopping to server in multiplayer.
                if (TryUseNetworkResourceBridge(out WorldResourceNetworkBridge bridge))
                {
                    bridge?.RequestHitTree(treecell);
                    return;
                }
                tree.Hit();
                SoilManager.Instance.OnHit(treecell, tree);
        }
    }

    public void Pickaxe()
    {
        if (!CanProcessLocalInput()) return;
        if (mainCamera == null || groundTileMap == null || player == null || playerMovement == null || SoilManager.Instance == null)
        {
            return;
        }

        if (playerMovement.isUsingPickaxe)
        {
            return;
        }

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;
        Vector3Int mouseCell = groundTileMap.WorldToCell(mouseWorld);
        Vector3Int playerCell = groundTileMap.WorldToCell(player.transform.position);
        Vector3Int distance = mouseCell - playerCell;
        bool isRange = CheckDistance(distance);
        if (isRange)
        {
            if (SoilManager.Instance.rockCells.TryGetValue(mouseCell, out Rock rock))
            {
                if (rock == null || rock.IsBroken)
                {
                    SoilManager.Instance.rockCells.Remove(mouseCell);
                    return;
                }

                Vector3 rockPos = rock.transform.position;
                Vector3Int rockcell = groundTileMap.WorldToCell(rockPos);
                ItemData pickaxeItem = hotbarController != null && hotbarController.SelectedSlot != null && !hotbarController.SelectedSlot.IsEmpty()
                    ? hotbarController.SelectedSlot.ItemData
                    : null;
                ResolvedMiningProfile miningProfile = MiningStatResolver.Resolve(pickaxeItem, CharacterStats.Instance);

                playerMovement.UsingPickaxe((Vector2)(mouseWorld - player.transform.position), rockPos, miningProfile.AnimationSpeed);
                // [MP-HOOK] Route rock mining to server in multiplayer.
                if (TryUseNetworkResourceBridge(out WorldResourceNetworkBridge bridge))
                {
                    bridge?.RequestHitRock(rockcell);
                    return;
                }
                rock.Hit(
                    player.gameObject,
                    pickaxeItem,
                    miningProfile.ToolTier,
                    miningProfile.MiningDamage,
                    miningProfile.Luck,
                    miningProfile.MiningYieldBonus);
                if (rock == null || rock.IsBroken)
                {
                    SoilManager.Instance.OnHitRock(rockcell);
                }
            }
            // [MP-HOOK] Allow Pickaxe to remove placed structures back into item drops.
            else if (PlaceableNetworkBridge.IsStructureAtCell(mouseCell))
            {
                Vector3 cellCenter = groundTileMap.GetCellCenterWorld(mouseCell);
                playerMovement.UsingPickaxe((Vector2)(mouseWorld - player.transform.position), cellCenter);
                PlaceableNetworkBridge bridge = PlaceableNetworkBridge.Instance != null
                    ? PlaceableNetworkBridge.Instance
                    : FindFirstObjectByType<PlaceableNetworkBridge>();
                bridge?.RequestRemoveStructure(mouseCell);
            }
        }
    }

    public void OnWaterAnimationComplete()
    {
        if (!CanProcessLocalInput()) return;
        // [MP-HOOK] Route watering to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            bridge?.RequestWater(targetCellWater);
            isWatering = false;
            return;
        }
        SoilManager.Instance.WaterSoil(targetCellWater);
        isWatering = false;
    }

    public void OnHoeAnimationComplete()
    {
        if (!CanProcessLocalInput()) return;
        // [MP-HOOK] Route tilling to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            bridge?.RequestTill(targetCellHoe);
            return;
        }
        SoilManager.Instance.Tilled(targetCellHoe);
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

    internal void OnShovelAnimationComplete()
    {
        if (!CanProcessLocalInput()) return;
        // [MP-HOOK] Route soil clearing to server in multiplayer.
        if (TryUseNetworkSoilBridge(out SoilManagerNetworkBridge bridge))
        {
            bridge?.RequestClearSoil(targetCellShovel);
            return;
        }
        SoilManager.Instance.ClearSoil(targetCellShovel);
        ActManager.instance.Action(QuestType.FillSoil);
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
            return;
        }
        if (!PlaceableNetworkBridge.CanPlaceAtCell(mouseCell))
        {
            Debug.LogWarning($"[FarmInputController] Cannot place '{activeSlot.ItemData.ItemID}' at {mouseCell}: cell is occupied.");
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
            bridge.RequestPlaceStructure(mouseCell, activeSlot.ItemData, groundTileMap);
            return;
        }

        if (bridge != null && bridge.RequestPlaceStructure(mouseCell, activeSlot.ItemData, groundTileMap))
        {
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
        }
    }

    #endregion
}