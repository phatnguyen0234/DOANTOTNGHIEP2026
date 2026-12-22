using System.Collections.Generic;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class ShopNPC : MonoBehaviour
{
    [Header("NPC Information")]
    [Tooltip("Unique identifier for JSON import/export and network sync (e.g., npc_seed_merchant).")]
    [SerializeField] private string npcId;

    [SerializeField] private string npcName;

    [Header("World-Space UI References")]
    [Tooltip("TMP_Text component floating above the NPC head to display NpcName.")]
    [SerializeField] private TMP_Text overheadNameText;

    [Tooltip("Default animated icon/bubble GameObject shown above the NPC when player is outside interaction range.")]
    [SerializeField] private GameObject defaultBubbleRoot;

    [Tooltip("Root GameObject of the text speech bubble shown for interaction prompts or new-stock alerts.")]
    [SerializeField] private GameObject speechBubbleRoot;

    [Tooltip("TMP_Text component inside the speech bubble.")]
    [SerializeField] private TMP_Text speechBubbleText;

    [Tooltip("Dialogue text shown when the local player enters the NPC interaction collider.")]
    [SerializeField] private string interactPromptDialogue = "Ấn F để mở shop";

    [Tooltip("Dialogue text shown when any new item unlocks in this shop.")]
    [SerializeField] private string newStockDialogue = "Có mặt hàng mới bạn có muốn xem thử không ?";

    [Tooltip("Auto-hide new-stock speech bubble after N seconds when player is outside range (set <= 0 to keep visible).")]
    [Min(0f)]
    [SerializeField] private float speechBubbleAutoHideSeconds = 8f;

    [Header("JSON Configuration (Editor Import)")]
    [Tooltip("Optional JSON TextAsset used by ShopNPCEditor to populate this NPC's stock.")]
    [SerializeField] private TextAsset shopConfigJson;

    [Header("1. Permanent Stock (Always Available)")]
    [Tooltip("Items permanently sold year-round regardless of season or day (subject to unlock conditions).")]
    [SerializeField] private List<ShopItem> permanentItems = new();

    [Header("2. Seasonal Stock (Refreshes Every Season)")]
    [Tooltip("Items available throughout matching seasons. Refreshes only when the season changes.")]
    [SerializeField] private List<ShopItem> seasonalItems = new();

    [Header("3. Daily Rotating Pool (Refreshes Every N Days)")]
    [Tooltip("Candidate pool for daily rotating items. Order must match between Server and Client.")]
    [SerializeField] private List<ShopItem> dailyPoolItems = new();

    [Tooltip("Number of random daily items displayed per rotation.")]
    [SerializeField] private int itemsPerRotation = 4;

    [Tooltip("Number of in-game days before the daily stock refreshes.")]
    [Min(1)]
    [SerializeField] private int daysBetweenRefresh = 1;

    [Header("Runtime Unlock Tracking")]
    [Tooltip("Caches material ItemIDs obtained by the player so unlocked items remain unlocked even if materials are later spent.")]
    [SerializeField] private List<string> obtainedMaterialIds = new();

    // Runtime state split by lifecycle bucket (Owned by Server in Multiplayer)
    private readonly List<ShopItem> permanentStock = new();
    private readonly List<ShopItem> seasonalStock = new();
    private readonly List<ShopItem> currentDailyStock = new();
    private readonly List<ShopItem> combinedDisplayStock = new();
    private readonly HashSet<string> activeHolidayIds = new();
    private readonly HashSet<string> knownUnlockedItemKeys = new();

    private Season currentSeason = Season.Spring;
    private int currentRotationSeed;
    private int daysSinceLastRefresh = 0;
    private bool isPlayerInRange;
    private bool isSubscribedToDayEvent;
    private bool isSubscribedToSeasonEvent;
    private bool isSubscribedToHolidayEvent;
    private bool isSubscribedToInventoryEvent;
    private bool hasInitializedUnlockSnapshot;
    private float speechBubbleHideTimer;

    public string NpcId => string.IsNullOrEmpty(npcId) ? NpcName : npcId;
    public string NpcName => string.IsNullOrEmpty(npcName) ? gameObject.name : npcName;
    public int CurrentRotationSeed => currentRotationSeed;
    public Season CurrentSeason => currentSeason;
    public int DaysSinceLastRefresh => daysSinceLastRefresh;

    private void Awake()
    {
        RefreshOverheadNameUI();
        ResetToDefaultBubbleState();
    }

    private void OnEnable()
    {
        TrySubscribeToExternalEvents();
    }

    private void Start()
    {
        RefreshOverheadNameUI();

        // Fallback subscription in case Managers initialized after ShopNPC.OnEnable()
        TrySubscribeToExternalEvents();

        Season initialSeason = TimeManager.Instance != null
            ? TimeManager.Instance.currentSeason
            : Season.Spring;

        // [MP-HOOK] Only the Server generates initial daily rotation in multiplayer; Clients wait for ShopNetworkBridge sync.
        bool isClientInMultiplayer = NetworkManager.Singleton != null &&
                                     NetworkManager.Singleton.IsListening &&
                                     !NetworkManager.Singleton.IsServer;
        if (isClientInMultiplayer)
        {
            currentSeason = initialSeason;
            BuildPermanentStock();
            BuildSeasonalStock(currentSeason);
            if (ShopNetworkBridge.Instance != null &&
                ShopNetworkBridge.Instance.TryGetShopRotation(NpcName, out int syncedSeed, out Season syncedSeason, out int syncedDays))
            {
                ApplyNetworkRotation(syncedSeed, syncedSeason, syncedDays);
            }
            else
            {
                ShopNetworkBridge.Instance?.ApplyStocksToNpc(this);
            }
        }
        else
        {
            InitializeAllBuckets(initialSeason);
        }

        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: false);
        CaptureInitialUnlockSnapshot();
    }

    private void OnDisable()
    {
        if (isSubscribedToSeasonEvent)
        {
            TimeManager.OnSeasonChanged -= HandleSeasonChanged;
            isSubscribedToSeasonEvent = false;
        }

        if (isSubscribedToHolidayEvent)
        {
            TimeManager.OnHolidayTriggered -= HandleHolidayTriggered;
            isSubscribedToHolidayEvent = false;
        }

        if (isSubscribedToDayEvent && TimeManager.Instance != null)
        {
            TimeManager.Instance.onNewDay -= HandleNewDay;
            isSubscribedToDayEvent = false;
        }

        if (isSubscribedToInventoryEvent)
        {
            Inventory localInv = ResolveLocalInventory();
            if (localInv != null)
            {
                localInv.OnInventoryChanged -= HandleInventoryChanged;
            }
            isSubscribedToInventoryEvent = false;
        }
    }

    private void TrySubscribeToExternalEvents()
    {
        if (!isSubscribedToSeasonEvent)
        {
            TimeManager.OnSeasonChanged += HandleSeasonChanged;
            isSubscribedToSeasonEvent = true;
        }

        if (!isSubscribedToHolidayEvent)
        {
            TimeManager.OnHolidayTriggered += HandleHolidayTriggered;
            isSubscribedToHolidayEvent = true;
        }

        if (!isSubscribedToDayEvent && TimeManager.Instance != null)
        {
            TimeManager.Instance.onNewDay += HandleNewDay;
            isSubscribedToDayEvent = true;
        }

        if (!isSubscribedToInventoryEvent)
        {
            Inventory localInv = ResolveLocalInventory();
            if (localInv != null)
            {
                localInv.OnInventoryChanged += HandleInventoryChanged;
                isSubscribedToInventoryEvent = true;
            }
        }
    }

    private void Update()
    {
        if (speechBubbleHideTimer > 0f)
        {
            speechBubbleHideTimer -= Time.deltaTime;
            if (speechBubbleHideTimer <= 0f)
            {
                if (isPlayerInRange)
                {
                    ShowInteractPromptBubble();
                }
                else
                {
                    ResetToDefaultBubbleState();
                }
            }
        }

        if (!isPlayerInRange)
            return;

        // [MP-HOOK] Gate the local shop shortcut while keeping speech updates active.
        if (GameplayInputGate.CanRead && Input.GetKeyDown(KeyCode.F))
        {
            TrySubscribeToExternalEvents();

            ShopManager shopManager = ShopManager.instance;
            if (shopManager == null)
                return;

            if (shopManager.IsShopOpen && shopManager.CurrentShopNpc == this)
            {
                shopManager.CloseShop();
                ShowInteractPromptBubble();
            }
            else
            {
                HideSpeechBubbleOnly();
                shopManager.OpenShop(this, GetCombinedShopStock());
            }
        }
    }

    /// <summary>
    /// Initializes Permanent, Seasonal, and Daily buckets when starting a session.
    /// </summary>
    public void InitializeAllBuckets(Season startSeason)
    {
        currentSeason = startSeason;
        BuildPermanentStock();
        BuildSeasonalStock(currentSeason);
        ServerGenerateNewRotation(notifyOnNewUnlock: false);
    }

    /// <summary>
    /// Triggered by TimeManager.OnSeasonChanged before onNewDay fires.
    /// Rebuilds seasonal stock and re-evaluates daily items for the new season without resetting permanent stock.
    /// </summary>
    private void HandleSeasonChanged(Season newSeason)
    {
        currentSeason = newSeason;
        BuildSeasonalStock(newSeason);
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && NetworkManager.Singleton.IsServer)
        {
            ShopNetworkBridge.Instance?.ClearStocksForNpcCycle(NpcName, StockCycleType.Seasonal);
            ShopNetworkBridge.Instance?.ClearStocksForNpcCycle(NpcName, StockCycleType.Daily);
            ShopNetworkBridge.Instance?.PublishShopRotation(NpcName, currentRotationSeed, currentSeason, daysSinceLastRefresh);
        }
        ApplyRotationFromSeed(currentRotationSeed, newSeason, notifyOnNewUnlock: true);
    }

    /// <summary>
    /// Triggered by TimeManager.OnHolidayTriggered right after onNewDay on matching holiday dates.
    /// </summary>
    private void HandleHolidayTriggered(HolidayEventData holiday)
    {
        if (holiday == null || string.IsNullOrEmpty(holiday.eventId))
            return;

        activeHolidayIds.Add(holiday.eventId);

        // Re-apply current daily rotation seed so holiday-restricted daily pool items become eligible today
        ApplyRotationFromSeed(currentRotationSeed, currentSeason, notifyOnNewUnlock: true);
    }

    /// <summary>
    /// Triggered automatically by TimeManager.Instance.onNewDay.
    /// Note: TimeManager invokes onNewDay BEFORE CheckAndTriggerHoliday(), so activeHolidayIds is cleared here.
    /// </summary>
    private void HandleNewDay()
    {
        // [MP-HOOK] Only the Server rolls new daily shop rotations in multiplayer.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsServer)
        {
            activeHolidayIds.Clear();
            CheckAndNotifyNewlyUnlockedItems();
            return;
        }

        activeHolidayIds.Clear();
        daysSinceLastRefresh++;

        if (daysSinceLastRefresh >= daysBetweenRefresh)
        {
            ServerGenerateNewRotation(notifyOnNewUnlock: true);
        }
        else
        {
            // Re-check MinDaysPlayed conditions on existing Permanent/Seasonal/Daily items
            CheckAndNotifyNewlyUnlockedItems();
            RefreshOpenShopUIIfNeeded();
        }
    }

    private void HandleInventoryChanged()
    {
        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: true);
    }

    private void BuildPermanentStock()
    {
        permanentStock.Clear();
        if (permanentItems == null)
            return;

        for (int i = 0; i < permanentItems.Count; i++)
        {
            if (permanentItems[i] != null && permanentItems[i].itemData != null)
            {
                permanentStock.Add(new ShopItem(permanentItems[i], StockCycleType.Permanent));
            }
        }
    }

    private void BuildSeasonalStock(Season season)
    {
        seasonalStock.Clear();
        if (seasonalItems == null)
            return;

        for (int i = 0; i < seasonalItems.Count; i++)
        {
            ShopItem template = seasonalItems[i];
            if (template != null && template.itemData != null && template.IsValidForSeason(season))
            {
                seasonalStock.Add(new ShopItem(template, StockCycleType.Seasonal));
            }
        }
    }

    /// <summary>
    /// [SERVER AUTHORITY] Generates a new seed and builds the daily rotating shop stock.
    /// When migrating to Multiplayer, sync 'currentRotationSeed' and 'currentSeason' to Clients.
    /// </summary>
    [ContextMenu("Force Refresh Daily Shop Stock")]
    public void ServerGenerateNewRotation()
    {
        ServerGenerateNewRotation(notifyOnNewUnlock: true);
    }

    private void ServerGenerateNewRotation(bool notifyOnNewUnlock)
    {
        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: false);

        daysSinceLastRefresh = 0;
        currentRotationSeed = UnityEngine.Random.Range(int.MinValue, int.MaxValue);

        ApplyRotationFromSeed(currentRotationSeed, currentSeason, notifyOnNewUnlock);

        // [MP-HOOK] Replicate the newly generated rotation seed & season to all Clients.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && NetworkManager.Singleton.IsServer)
        {
            ShopNetworkBridge.Instance?.ClearStocksForNpcCycle(NpcName, StockCycleType.Daily);
            ShopNetworkBridge.Instance?.PublishShopRotation(NpcName, currentRotationSeed, currentSeason, daysSinceLastRefresh);
        }
    }

    // [MP-HOOK] Applies a server-replicated daily rotation seed on Clients.
    public void ApplyNetworkRotation(int seed, Season season, int syncedDaysSinceLastRefresh)
    {
        currentRotationSeed = seed;
        daysSinceLastRefresh = syncedDaysSinceLastRefresh;
        if (currentSeason != season)
        {
            currentSeason = season;
            BuildSeasonalStock(season);
        }
        ApplyRotationFromSeed(seed, season, notifyOnNewUnlock: hasInitializedUnlockSnapshot);
        ShopNetworkBridge.Instance?.ApplyStocksToNpc(this);
    }

    // [MP-HOOK] Helpers for server-authoritative ShopNetworkBridge purchases and stock replication.
    internal ShopItem FindActiveShopItem(StockCycleType cycleType, string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return null;

        List<ShopItem> bucket = cycleType switch
        {
            StockCycleType.Permanent => permanentStock,
            StockCycleType.Seasonal => seasonalStock,
            StockCycleType.Daily => currentDailyStock,
            _ => null
        };
        if (bucket == null) return null;

        for (int i = 0; i < bucket.Count; i++)
        {
            ShopItem entry = bucket[i];
            if (entry != null && entry.itemData != null &&
                string.Equals(entry.itemData.ItemID, itemId, System.StringComparison.Ordinal))
            {
                return entry;
            }
        }
        return null;
    }

    internal bool IsServerPurchaseAllowed(ShopItem shopItem, InventoryNetworkBridge buyerInventory)
    {
        if (shopItem == null || shopItem.itemData == null) return false;
        if (!shopItem.IsValidForSeason(currentSeason)) return false;

        ShopUnlockCondition condition = shopItem.unlockCondition;
        if (condition == null) return true;

        return condition.conditionType switch
        {
            ShopUnlockConditionType.MinDaysPlayed => GetTotalDaysPlayed() >= condition.requiredDaysPlayed,
            ShopUnlockConditionType.RequiredMaterialObtained =>
                condition.requiredMaterial == null ||
                (buyerInventory != null &&
                 buyerInventory.HasItemServer(
                     new FixedString64Bytes(condition.requiredMaterial.ItemID),
                     1)),
            ShopUnlockConditionType.HolidayOnly => IsHolidayConditionMet(condition.requiredHolidayEventId),
            _ => true
        };
    }

    internal bool ApplyNetworkStock(StockCycleType cycleType, string itemId, int remainingStock)
    {
        ShopItem entry = FindActiveShopItem(cycleType, itemId);
        if (entry == null || entry.IsUnlimited) return false;
        entry.stock = Mathf.Max(0, remainingStock);
        return true;
    }

    /// <summary>
    /// [DETERMINISTIC CLIENT/SERVER LOGIC] Reconstructs the exact same daily items given the same seed and season.
    /// </summary>
    public void ApplyRotationFromSeed(int seed, Season season)
    {
        ApplyRotationFromSeed(seed, season, notifyOnNewUnlock: hasInitializedUnlockSnapshot);
    }

    private void ApplyRotationFromSeed(int seed, Season season, bool notifyOnNewUnlock)
    {
        currentDailyStock.Clear();

        if (dailyPoolItems != null && dailyPoolItems.Count > 0)
        {
            List<int> validIndices = new();
            for (int i = 0; i < dailyPoolItems.Count; i++)
            {
                ShopItem candidate = dailyPoolItems[i];
                if (candidate != null &&
                    candidate.itemData != null &&
                    candidate.IsValidForSeason(season) &&
                    IsItemUnlocked(candidate))
                {
                    validIndices.Add(i);
                }
            }

            // Deterministic RNG ensures Server and all Clients get the exact same item rotation
            System.Random deterministicRng = new System.Random(seed);

            for (int i = validIndices.Count - 1; i > 0; i--)
            {
                int randomIndex = deterministicRng.Next(0, i + 1);
                (validIndices[i], validIndices[randomIndex]) = (validIndices[randomIndex], validIndices[i]);
            }

            int countToPick = Mathf.Min(itemsPerRotation, validIndices.Count);
            for (int i = 0; i < countToPick; i++)
            {
                int selectedPoolIndex = validIndices[i];
                currentDailyStock.Add(new ShopItem(dailyPoolItems[selectedPoolIndex], StockCycleType.Daily));
            }
        }

        if (notifyOnNewUnlock)
        {
            CheckAndNotifyNewlyUnlockedItems();
        }

        RefreshOpenShopUIIfNeeded();

        Debug.Log($"[ShopNPC] {NpcName} rotated daily stock (Season: {season}, Seed: {seed}, Next refresh in {daysBetweenRefresh} day(s)).");
    }

    /// <summary>
    /// Evaluates whether a ShopItem satisfies its configured unlock condition.
    /// </summary>
    public bool IsItemUnlocked(ShopItem shopItem)
    {
        if (shopItem == null || shopItem.itemData == null)
            return false;

        ShopUnlockCondition condition = shopItem.unlockCondition;
        if (condition == null || condition.conditionType == ShopUnlockConditionType.None)
            return true;

        switch (condition.conditionType)
        {
            case ShopUnlockConditionType.None:
                return true;

            case ShopUnlockConditionType.MinDaysPlayed:
                return GetTotalDaysPlayed() >= condition.requiredDaysPlayed;

            case ShopUnlockConditionType.RequiredMaterialObtained:
                return HasObtainedRequiredMaterial(condition.requiredMaterial);

            case ShopUnlockConditionType.HolidayOnly:
                return IsHolidayConditionMet(condition.requiredHolidayEventId);

            default:
                return true;
        }
    }

    /// <summary>
    /// Returns total in-game days elapsed.
    /// </summary>
    private int GetTotalDaysPlayed()
    {
        // TODO [SaveManager & Cross-Scene Persistence]: Connect this to SaveManager or a persistent world progression tracker
        // so playtime/day milestones persist accurately across scene transitions and loaded save files.
        return TimeManager.Instance != null ? TimeManager.Instance.totalDaysElapsed : 0;
    }

    /// <summary>
    /// Checks whether the player has obtained the specified material item (cached history or currently in Inventory).
    /// </summary>
    private bool HasObtainedRequiredMaterial(ItemData requiredMaterial)
    {
        if (requiredMaterial == null)
            return true;

        string key = GetMaterialTrackingKey(requiredMaterial);
        if (obtainedMaterialIds.Contains(key))
            return true;

        Inventory playerInv = ResolveLocalInventory();
        if (playerInv != null && playerInv.HasItem(requiredMaterial, 1))
        {
            obtainedMaterialIds.Add(key);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Scans configured shop buckets and records any required materials currently held in Inventory.Instance.
    /// Refreshes open shop UI without re-rolling daily stock counts.
    /// </summary>
    public void SyncObtainedMaterialsFromInventory()
    {
        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: hasInitializedUnlockSnapshot);
    }

    private void SyncObtainedMaterialsFromInventory(bool notifyOnNewUnlock)
    {
        Inventory playerInv = ResolveLocalInventory();
        if (playerInv == null)
            return;

        bool unlockedNewMaterial = false;
        unlockedNewMaterial |= CacheObtainedMaterialsInBucket(permanentStock, playerInv);
        unlockedNewMaterial |= CacheObtainedMaterialsInBucket(seasonalStock, playerInv);
        unlockedNewMaterial |= CacheObtainedMaterialsInBucket(dailyPoolItems, playerInv);

        if (unlockedNewMaterial)
        {
            if (notifyOnNewUnlock)
            {
                CheckAndNotifyNewlyUnlockedItems();
            }
            RefreshOpenShopUIIfNeeded();
        }
    }

    private bool CacheObtainedMaterialsInBucket(List<ShopItem> bucket, Inventory playerInv)
    {
        if (bucket == null)
            return false;

        bool foundNew = false;
        for (int i = 0; i < bucket.Count; i++)
        {
            ShopItem item = bucket[i];
            if (item?.unlockCondition == null ||
                item.unlockCondition.conditionType != ShopUnlockConditionType.RequiredMaterialObtained)
            {
                continue;
            }

            ItemData requiredMat = item.unlockCondition.requiredMaterial;
            if (requiredMat == null)
                continue;

            string key = GetMaterialTrackingKey(requiredMat);
            if (!obtainedMaterialIds.Contains(key) && playerInv.HasItem(requiredMat, 1))
            {
                obtainedMaterialIds.Add(key);
                foundNew = true;
            }
        }

        return foundNew;
    }

    private static Inventory ResolveLocalInventory()
    {
        return PlayerNetworkAvatar.GetLocalPlayerInventory()
            ?? Inventory.Instance
            ?? FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
    }

    private static string GetMaterialTrackingKey(ItemData item)
    {
        return !string.IsNullOrEmpty(item.ItemID) ? item.ItemID : item.name;
    }

    /// <summary>
    /// Registers an obtained material ItemID manually (e.g., from external systems or save loading).
    /// </summary>
    public void NotifyMaterialObtained(string materialItemId)
    {
        if (string.IsNullOrEmpty(materialItemId) || obtainedMaterialIds.Contains(materialItemId))
            return;

        obtainedMaterialIds.Add(materialItemId);
        CheckAndNotifyNewlyUnlockedItems();
        RefreshOpenShopUIIfNeeded();
    }

    private bool IsHolidayConditionMet(string requiredEventId)
    {
        if (activeHolidayIds.Count == 0)
            return false;

        // Empty eventId means any active holiday unlocks the item
        if (string.IsNullOrEmpty(requiredEventId))
            return true;

        return activeHolidayIds.Contains(requiredEventId);
    }

    /// <summary>
    /// Merges unlocked Permanent, Seasonal, and Daily buckets into a single list for ShopManager UI rendering.
    /// </summary>
    public List<ShopItem> GetCombinedShopStock()
    {
        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: false);
        combinedDisplayStock.Clear();

        AppendUnlockedItems(permanentStock, combinedDisplayStock);
        AppendUnlockedItems(seasonalStock, combinedDisplayStock);
        AppendUnlockedItems(currentDailyStock, combinedDisplayStock);

        return combinedDisplayStock;
    }

    private void AppendUnlockedItems(List<ShopItem> sourceBucket, List<ShopItem> destination)
    {
        for (int i = 0; i < sourceBucket.Count; i++)
        {
            if (IsItemUnlocked(sourceBucket[i]))
            {
                destination.Add(sourceBucket[i]);
            }
        }
    }

    private void RefreshOpenShopUIIfNeeded()
    {
        if (ShopManager.instance != null &&
            ShopManager.instance.IsShopOpen &&
            ShopManager.instance.CurrentShopNpc == this)
        {
            ShopManager.instance.OpenShop(this, GetCombinedShopStock());
        }
    }

    #region World-Space Name & Bubble State Machine

    private void RefreshOverheadNameUI()
    {
        if (overheadNameText != null)
        {
            overheadNameText.text = NpcName;
        }
    }

    private void CaptureInitialUnlockSnapshot()
    {
        knownUnlockedItemKeys.Clear();
        CollectUnlockedKeysFromBucket(permanentStock, StockCycleType.Permanent);
        CollectUnlockedKeysFromBucket(seasonalStock, StockCycleType.Seasonal);
        CollectUnlockedKeysFromBucket(currentDailyStock, StockCycleType.Daily);
        hasInitializedUnlockSnapshot = true;
    }

    private void CollectUnlockedKeysFromBucket(List<ShopItem> bucket, StockCycleType cycle)
    {
        if (bucket == null) return;

        for (int i = 0; i < bucket.Count; i++)
        {
            ShopItem item = bucket[i];
            if (IsItemUnlocked(item))
            {
                knownUnlockedItemKeys.Add(BuildUnlockSnapshotKey(item, cycle));
            }
        }
    }

    private void CheckAndNotifyNewlyUnlockedItems()
    {
        if (!hasInitializedUnlockSnapshot)
        {
            CaptureInitialUnlockSnapshot();
            return;
        }

        bool hasAnyNewItem = false;
        hasAnyNewItem |= ScanBucketForNewUnlocks(permanentStock, StockCycleType.Permanent);
        hasAnyNewItem |= ScanBucketForNewUnlocks(seasonalStock, StockCycleType.Seasonal);
        hasAnyNewItem |= ScanBucketForNewUnlocks(currentDailyStock, StockCycleType.Daily);

        if (hasAnyNewItem)
        {
            ShowNewStockSpeechBubble();
        }
    }

    private bool ScanBucketForNewUnlocks(List<ShopItem> bucket, StockCycleType cycle)
    {
        if (bucket == null) return false;

        bool foundNew = false;
        for (int i = 0; i < bucket.Count; i++)
        {
            ShopItem item = bucket[i];
            if (!IsItemUnlocked(item))
                continue;

            string key = BuildUnlockSnapshotKey(item, cycle);
            if (knownUnlockedItemKeys.Add(key))
            {
                foundNew = true;
            }
        }
        return foundNew;
    }

    private static string BuildUnlockSnapshotKey(ShopItem item, StockCycleType cycle)
    {
        string id = !string.IsNullOrEmpty(item.itemData.ItemID) ? item.itemData.ItemID : item.itemData.name;
        return $"{cycle}:{id}";
    }

    /// <summary>
    /// Default idle state when player is outside range: shows animated default icon bubble and hides text speech bubble.
    /// </summary>
    public void ResetToDefaultBubbleState()
    {
        speechBubbleHideTimer = 0f;

        if (speechBubbleRoot != null)
        {
            speechBubbleRoot.SetActive(false);
        }

        if (defaultBubbleRoot != null)
        {
            defaultBubbleRoot.SetActive(true);
        }
    }

    /// <summary>
    /// Player-in-range state: hides default animated icon bubble and shows "Ấn F để mở shop".
    /// </summary>
    public void ShowInteractPromptBubble()
    {
        speechBubbleHideTimer = 0f;

        if (defaultBubbleRoot != null)
        {
            defaultBubbleRoot.SetActive(false);
        }

        if (speechBubbleText != null)
        {
            speechBubbleText.text = interactPromptDialogue;
        }

        if (speechBubbleRoot != null)
        {
            speechBubbleRoot.SetActive(true);
        }
    }

    /// <summary>
    /// New-stock alert state: hides default icon bubble and shows new-stock dialogue temporarily.
    /// </summary>
    public void ShowNewStockSpeechBubble()
    {
        if (defaultBubbleRoot != null)
        {
            defaultBubbleRoot.SetActive(false);
        }

        if (speechBubbleText != null)
        {
            speechBubbleText.text = newStockDialogue;
        }

        if (speechBubbleRoot != null)
        {
            speechBubbleRoot.SetActive(true);
        }

        speechBubbleHideTimer = speechBubbleAutoHideSeconds;
    }

    /// <summary>
    /// Hides the text speech bubble without re-enabling the default bubble (used while the shop screen is actively open).
    /// </summary>
    private void HideSpeechBubbleOnly()
    {
        speechBubbleHideTimer = 0f;
        if (speechBubbleRoot != null)
        {
            speechBubbleRoot.SetActive(false);
        }
    }

    #endregion

    private void OnTriggerEnter2D(Collider2D collision)
    {
        // [MP-HOOK] Only trigger shop prompt for the local owning player in multiplayer.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = collision.GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsOwner) return;
        }
        if (!collision.CompareTag("Player"))
            return;

        isPlayerInRange = true;
        TrySubscribeToExternalEvents();
        SyncObtainedMaterialsFromInventory(notifyOnNewUnlock: false);
        ShowInteractPromptBubble();
        Debug.Log($"Press F to buy from {NpcName}");
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        // [MP-HOOK] Only close shop UI for the local owning player in multiplayer.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = collision.GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsOwner) return;
        }
        if (!collision.CompareTag("Player"))
            return;

        isPlayerInRange = false;
        ResetToDefaultBubbleState();

        ShopManager shopManager = ShopManager.instance;
        if (shopManager != null && shopManager.CurrentShopNpc == this)
        {
            shopManager.CloseShop();
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (overheadNameText != null)
        {
            overheadNameText.text = NpcName;
        }
    }

    public TextAsset EditorShopConfigJson
    {
        get => shopConfigJson;
        set => shopConfigJson = value;
    }

    public int EditorItemsPerRotation => itemsPerRotation;
    public int EditorDaysBetweenRefresh => daysBetweenRefresh;
    public List<ShopItem> EditorPermanentItems => permanentItems;
    public List<ShopItem> EditorSeasonalItems => seasonalItems;
    public List<ShopItem> EditorDailyPoolItems => dailyPoolItems;

    /// <summary>
    /// Editor-only helper invoked by ShopNPCEditor to populate this NPC from a parsed JSON config.
    /// </summary>
    public void EditorApplyImportedConfig(
        string importedNpcId,
        string importedNpcName,
        int importedItemsPerRotation,
        int importedDaysBetweenRefresh,
        List<ShopItem> importedPermanent,
        List<ShopItem> importedSeasonal,
        List<ShopItem> importedDailyPool)
    {
        if (!string.IsNullOrWhiteSpace(importedNpcId))
            npcId = importedNpcId.Trim();

        if (!string.IsNullOrWhiteSpace(importedNpcName))
            npcName = importedNpcName.Trim();

        itemsPerRotation = Mathf.Max(1, importedItemsPerRotation);
        daysBetweenRefresh = Mathf.Max(1, importedDaysBetweenRefresh);

        permanentItems = importedPermanent ?? new List<ShopItem>();
        seasonalItems = importedSeasonal ?? new List<ShopItem>();
        dailyPoolItems = importedDailyPool ?? new List<ShopItem>();

        RefreshOverheadNameUI();
    }
#endif
}