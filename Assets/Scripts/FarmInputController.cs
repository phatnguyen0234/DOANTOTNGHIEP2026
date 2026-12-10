using UnityEngine;
using UnityEngine.Tilemaps;
using System.Collections.Generic;
using UnityEngine.EventSystems;
using System;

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
        ResolveDependencies();
        SelectTool();

        bool isPointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool isBagOpen = inventory != null && inventory.IsBagOpen;

        if (CurrentTool == FarmTool.Seed && !isPointerOverUI && !isBagOpen)
        {
            HighLight();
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
        if (Inventory.Instance != null)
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
            inventory = FindAnyObjectByType<Inventory>();
        }

        if (hotbarController == null)
        {
            hotbarController = FindAnyObjectByType<HotbarController>();
            if (hotbarController != null && isActiveAndEnabled)
            {
                hotbarController.OnSelectedSlotChanged -= HandleSelectedSlotChanged;
                hotbarController.OnSelectedSlotChanged += HandleSelectedSlotChanged;
            }
        }

        if (PlayerMovement.instance != null)
        {
            if (playerMovement != PlayerMovement.instance || player == null)
            {
                playerMovement = PlayerMovement.instance;
                player = playerMovement.transform;
            }
        }
        else if (player == null || playerMovement == null)
        {
            GameObject playerObj = GameObject.FindGameObjectWithTag("Player");
            if (playerObj != null)
            {
                player = playerObj.transform;
                playerMovement = playerObj.GetComponent<PlayerMovement>();
            }
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }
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
            hotbarController = FindAnyObjectByType<HotbarController>();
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
        SoilManager.Instance.ClearCropTile(targetCellSickle);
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
            playerMovement.TryUseHoe(disWorld);
        }
        else
        {
            targetCellHoe = playerCell + Offset(playerMovement.FacingDirection); 
            playerMovement.TryUseHoe(playerMovement.FacingDirection);
        }
    }

    public void Seed()
    {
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
            if (SoilManager.Instance.farmCells.TryGetValue(mouseCell, out CropTile crop) && crop != null)
            {
                    CropQuality harvestQuality = QualityCalculator.DetermineQuality(cell.fertilizer);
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
        // Chỉ trừ 1 phân bón ở ô hotbar đang chọn khi bón thành công (ô đất đã cuốc và chưa có phân)
        if (SoilManager.Instance.ApplyFertilizer(mouseCell, fertilizer) && hotbarController != null)
        {
            hotbarController.ConsumeSelected(1);
        }
    }

    public void Axe()
    {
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
                tree.Hit();
                Vector3Int treecell = groundTileMap.WorldToCell(tree.transform.position);
                SoilManager.Instance.OnHit(treecell, tree);
        }
    }

    public void Pickaxe()
    {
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
        }
    }

    public void OnWaterAnimationComplete()
    {
        SoilManager.Instance.WaterSoil(targetCellWater);
        isWatering = false;
    }

    public void OnHoeAnimationComplete()
    {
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
        SoilManager.Instance.ClearSoil(targetCellShovel);
    }

    #endregion
}