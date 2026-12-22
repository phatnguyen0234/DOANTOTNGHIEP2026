using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

// Quản lý chăn nuôi trong scene Main: giữ dữ liệu con vật (RanchData), sinh con vật ra bãi quây,
// xử lý ngày mới (đói lại, con non lớn), phím nhanh J (cho cả trang trại ăn) / K (thu hoạch tất cả) và lưu / tải cùng SaveManager.
// Cầm con giống (gà con, bê con...) chuột phải vào bãi quây / chuồng đúng loại để thả con vật vào đó.
public class RanchManager : MonoBehaviour
{
    [System.Serializable]
    public class StarterAnimal
    {
        public AnimalSpecies species;
        public int variant;
        public string houseId = "Coop";
        public bool adult = true;
    }

    public static RanchManager Instance { get; private set; }

    [SerializeField] private List<AnimalSpecies> species = new List<AnimalSpecies>();
    [SerializeField] private List<AnimalHouse> houses = new List<AnimalHouse>();
    [SerializeField] private FarmAnimal animalPrefab;
    [Tooltip("Con vật có sẵn khi bắt đầu game lần đầu.")]
    [SerializeField] private List<StarterAnimal> starterAnimals = new List<StarterAnimal>();
    [SerializeField, Range(0f, 1f)] private float largeProductChance = 0.6f;

    [Header("Phím nhanh (đứng trong khu trang trại)")]
    [SerializeField] private KeyCode feedAllKey = KeyCode.J;
    [SerializeField] private KeyCode harvestAllKey = KeyCode.K;
    [Tooltip("Khu trang trại = khung bao các bãi quây, nới thêm từng này ô (phía trên nới gấp đôi để gồm cả chuồng).")]
    [SerializeField, Min(0f)] private float quickActionMargin = 3f;

    [Header("Test (chỉ chạy trong Editor / bản Development)")]
    [Tooltip("Ấn phím này để nhận thức ăn + con giống test vào túi.")]
    [SerializeField] private KeyCode testFoodKey = KeyCode.F9;
    [SerializeField] private string[] testFoodIds = { "carrot", "rice" };
    [SerializeField, Min(1)] private int testFoodAmount = 20;
    [SerializeField] private string[] testAnimalIds = { "animal_chicken", "animal_cow" };
    [SerializeField, Min(0)] private int testAnimalAmount = 2;

    private RanchData data;
    private readonly Dictionary<int, FarmAnimal> spawned = new Dictionary<int, FarmAnimal>();
    private readonly HashSet<int> pendingTakeOutIds = new HashSet<int>();
    private bool initialized;
    private TimeManager subscribedTime;
    private HotbarController hotbar;

    public IReadOnlyList<AnimalHouse> Houses => houses;
    public float LargeProductChance => largeProductChance;
    internal bool HasInitializedAnimals => initialized;
    internal IEnumerable<AnimalRecord> TamedAnimals => data.animals.Where(record => record.wasTamed);
    internal FarmAnimal AnimalPrefab => animalPrefab;

    // Đang cầm con giống trên tay -> chuột phải dùng để thả con vật (chuồng, máng, con vật khác bỏ qua cú bấm này).
    // BF-19: a live adult taken out of the pen counts too.
    public bool IsHoldingAnimal
    {
        get
        {
            ItemData held = HeldItem();
            return SpeciesForPurchase(held) != null || SpeciesForLiveItem(held) != null;
        }
    }

    private void Awake()
    {
        Instance = this;
    }

    private IEnumerator Start()
    {
        if (TimeManager.Instance != null)
        {
            subscribedTime = TimeManager.Instance;
            subscribedTime.onNewDay += HandleNewDay;
        }

        // Chờ 1 frame để SaveManager.LoadGame() kịp đưa dữ liệu đã lưu vào (RestoreData).
        yield return null;
        EnsureInitialized();
    }

    private void OnDisable()
    {
        if (subscribedTime != null) subscribedTime.onNewDay -= HandleNewDay;
        subscribedTime = null;
    }

    private void OnDestroy()
    {
        pendingTakeOutIds.Clear();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        // [MP-HOOK] Gate ranch gameplay input independently of simulation callbacks.
        if (!initialized || !GameplayInputGate.CanRead) return;

        if ((Application.isEditor || Debug.isDebugBuild) && Input.GetKeyDown(testFoodKey)) GiveTestFood();
        if (Input.GetMouseButtonDown(1)) TryPlaceHeldAnimal();

        bool feed = Input.GetKeyDown(feedAllKey);
        bool harvest = !feed && Input.GetKeyDown(harvestAllKey);
        if (!feed && !harvest) return;

        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;
        Vector3 at = player.transform.position + new Vector3(0f, 0.6f, 0f);
        if (!InRanchZone(player.transform.position))
        {
            RanchFeedback.Text(at, "Lại gần trang trại để cho ăn (J) / thu hoạch (K)", RanchFeedback.Info);
            return;
        }

        if (feed) FeedAll(null, at);
        else HarvestAll(at);
    }

    // Phím test: thêm cà rốt + thóc + gà con, bê con vào túi để thử cho ăn và thả con vật.
    private void GiveTestFood()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        List<string> given = new List<string>();
        GiveTestItems(testFoodIds, testFoodAmount, player.transform.position, given);
        GiveTestItems(testAnimalIds, testAnimalAmount, player.transform.position, given);
        if (given.Count > 0) RanchFeedback.Text(player.transform.position + new Vector3(0f, 0.6f, 0f), "+ " + string.Join(", ", given), RanchFeedback.Good);
    }

    private void GiveTestItems(string[] ids, int amount, Vector3 at, List<string> given)
    {
        if (ids == null || amount <= 0) return;
        foreach (string id in ids)
        {
            ItemData item = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(id) : null;
            if (item == null) item = species.Where(s => s != null && s.foods != null).SelectMany(s => s.foods).FirstOrDefault(f => f != null && f.ItemID == id);
            if (item == null) item = species.Select(s => s != null ? s.purchaseItem : null).FirstOrDefault(p => p != null && p.ItemID == id);
            if (item == null) continue;
            GiveItem(item, amount, at);
            given.Add($"{amount} {ShortName(item)}");
        }
    }

    // ---------- Thả con vật đang cầm ----------

    // Cầm con giống, chuột phải vào bãi quây hoặc toà chuồng: thả con non ngay chỗ bấm.
    // Gà, vịt chỉ thả vào chuồng gà; bò, dê, cừu chỉ thả vào chuồng bò; chuồng đầy thì báo.
    private void TryPlaceHeldAnimal()
    {
        ItemData held = HeldItem();
        AnimalSpecies sp = SpeciesForPurchase(held);
        // BF-19: a live adult item places an adult back into the pen.
        bool adult = false;
        if (sp == null)
        {
            sp = SpeciesForLiveItem(held);
            adult = sp != null;
        }
        if (sp == null) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;   // đang bấm lên giao diện

        PlayerMovement player = PlayerMovement.instance;
        Camera cam = Camera.main;
        if (player == null || cam == null) return;

        Vector2 point = cam.ScreenToWorldPoint(Input.mousePosition);
        AnimalHouse house = houses.FirstOrDefault(h => h != null && h.ContainsPlacementPoint(point));
        bool nearRanch = InRanchZone(player.transform.position);
        if (house == null)
        {
            if (nearRanch) RanchFeedback.Text(point, $"Chuột phải vào trong bãi quây để thả {sp.displayName}", RanchFeedback.Info);
            return;
        }
        if (!nearRanch)
        {
            RanchFeedback.Text(point, "Lại gần chuồng hơn để thả", RanchFeedback.Info);
            return;
        }
        if (sp.home != house.Home)
        {
            AnimalHouse right = houses.FirstOrDefault(h => h != null && h.Home == sp.home);
            string rightName = right != null ? right.DisplayName.ToLower() : "chuồng khác";
            RanchFeedback.Text(point, $"{sp.displayName} phải thả vào {rightName}, không thả vào {house.DisplayName.ToLower()}", RanchFeedback.Warn);
            return;
        }
        if (CountIn(house.HouseId) >= house.Capacity)
        {
            RanchFeedback.Text(point, $"{house.DisplayName} đã đầy ({house.Capacity}/{house.Capacity} con)", RanchFeedback.Warn);
            return;
        }
        if (Inventory.Instance == null || !Inventory.Instance.TryRemoveItem(held, 1)) return;

        AddAnimal(sp, house, adult, -1, false, house.ClampToPen(point), adult && sp.IsTamable);
        // BF-19: only a newly bought animal counts for the quest, so taking out and placing back cannot farm it.
        if (!adult) ActManager.instance.Action(QuestType.AddAnimal);
        string what = adult ? sp.displayName : $"{sp.displayName} con";
        RanchFeedback.Text(point, $"Đã thả {what} vào {house.DisplayName.ToLower()} ({CountIn(house.HouseId)}/{house.Capacity})", RanchFeedback.Good);
    }

    // BF-19 (menu "Lấy ra khỏi chuồng"): an adult leaves the ranch as its live item, to sell in the shipping bin or place back later.
    public bool TakeOut(FarmAnimal animal)
    {
        if (animal == null || animal.Record == null || animal.Species == null) return false;
        EnsureInitialized();

        AnimalSpecies sp = animal.Species;
        Vector3 at = animal.transform.position;
        if (sp.liveItem == null)
        {
            RanchFeedback.Text(at, $"{sp.displayName} chưa lấy ra được (thiếu vật phẩm, chạy Tools > Map > Build Animal Menu)", RanchFeedback.Warn);
            return false;
        }
        if (!animal.IsAdult)
        {
            RanchFeedback.Text(at, $"{sp.displayName} còn nhỏ, lớn rồi mới lấy ra được", RanchFeedback.Info);
            return false;
        }

        AnimalRecord record = animal.Record;
        if (pendingTakeOutIds.Contains(record.id) || !data.animals.Contains(record)) return false;

        Inventory targetInventory = PlayerNetworkAvatar.GetLocalPlayerInventory() ?? Inventory.Instance;
        if (targetInventory != null && targetInventory.AddItem(sp.liveItem, 1) == 0)
        {
            CompleteTakeOut(animal, record, sp, at, droppedToGround: false);
            return true;
        }

        ItemDropSpawner spawner = ItemDropSpawner.Instance;
        if (spawner == null)
        {
            RanchFeedback.Text(at, $"Túi đồ đã đầy và không thể thả {ShortName(sp.liveItem)} ra đất", RanchFeedback.Warn);
            return false;
        }

        Vector3 dropOrigin = PlayerMovement.instance != null ? PlayerMovement.instance.transform.position : at;
        bool isClientOnly = Unity.Netcode.NetworkManager.Singleton != null &&
                            Unity.Netcode.NetworkManager.Singleton.IsListening &&
                            !Unity.Netcode.NetworkManager.Singleton.IsServer &&
                            !LocalAreaTransition.GetLocalAreaSceneAt(dropOrigin).IsValid();

        if (!isClientOnly)
        {
            if (!spawner.TrySpawnLocalPlayerDrop(sp.liveItem, 1, dropOrigin))
            {
                RanchFeedback.Text(at, $"Túi đồ đã đầy và không thể thả {ShortName(sp.liveItem)} ra đất", RanchFeedback.Warn);
                return false;
            }

            CompleteTakeOut(animal, record, sp, at, droppedToGround: true);
            return true;
        }

        pendingTakeOutIds.Add(record.id);
        bool dispatched = spawner.TrySpawnLocalPlayerDrop(
            sp.liveItem,
            1,
            dropOrigin,
            CropQuality.Normal,
            success =>
            {
                pendingTakeOutIds.Remove(record.id);
                if (!success)
                {
                    if (animal != null)
                    {
                        RanchFeedback.Text(animal.transform.position, $"Túi đồ đã đầy và không thể thả {ShortName(sp.liveItem)} ra đất", RanchFeedback.Warn);
                    }
                    return;
                }

                if (this == null || animal == null || !data.animals.Contains(record)) return;
                CompleteTakeOut(animal, record, sp, animal.transform.position, droppedToGround: true);
            },
            transactionId: record.id,
            transactionKind: 1);

        if (!dispatched)
        {
            pendingTakeOutIds.Remove(record.id);
            RanchFeedback.Text(at, $"Túi đồ đã đầy và không thể thả {ShortName(sp.liveItem)} ra đất", RanchFeedback.Warn);
            return false;
        }

        return true;
    }

    internal static bool CanCompleteTakeOut(int animalId)
    {
        return Instance != null && Instance.CanCompleteTakeOutInternal(animalId);
    }

    internal static void NotifyOverflowDropSpawned(int animalId)
    {
        Instance?.CompleteTakeOutById(animalId);
    }

    private bool CanCompleteTakeOutInternal(int animalId)
    {
        EnsureInitialized();
        if (!spawned.TryGetValue(animalId, out FarmAnimal animal) || animal == null || animal.Record == null)
        {
            return false;
        }
        return data.animals.Contains(animal.Record);
    }

    private void CompleteTakeOutById(int animalId)
    {
        if (!CanCompleteTakeOutInternal(animalId)) return;

        FarmAnimal animal = spawned[animalId];
        AnimalRecord record = animal.Record;
        AnimalSpecies sp = animal.Species;
        if (record == null || sp == null) return;
        CompleteTakeOut(animal, record, sp, animal.transform.position, droppedToGround: true);
    }

    private void CompleteTakeOut(FarmAnimal animal, AnimalRecord record, AnimalSpecies sp, Vector3 at, bool droppedToGround)
    {
        if (animal.IsReadyToHarvest) animal.Harvest(true);
        if (!data.animals.Remove(record)) return;
        spawned.Remove(record.id);
        // [MP-HOOK] BF-19: other players stop seeing a tamed animal that left the ranch.
        if (record.wasTamed) RanchVisibilityNetworkBridge.UnpublishLocalAnimal(record.id);
        Destroy(animal.gameObject);

        UpdateTroughs();
        string deliveryMsg = droppedToGround
            ? $"Túi đầy — đã thả {ShortName(sp.liveItem)} ra đất\nBỏ vào thùng giao hàng để bán ({sp.liveItem.SellPrice}đ)"
            : $"Đã cho {ShortName(sp.liveItem)} vào túi\nBỏ vào thùng giao hàng để bán ({sp.liveItem.SellPrice}đ)";
        RanchFeedback.Text(at, deliveryMsg, RanchFeedback.Good);
    }

    private ItemData HeldItem()
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarController>();
        InventorySlot slot = hotbar != null ? hotbar.SelectedSlot : null;
        return slot != null && !slot.IsEmpty() ? slot.ItemData : null;
    }

    // ---------- Lưu / tải (gọi từ SaveManager) ----------

    public void RestoreData(RanchData saved)
    {
        if (saved == null) return;   // save cũ chưa có phần chăn nuôi -> dùng khởi tạo mặc định
        data = saved;
        if (data.animals == null) data.animals = new List<AnimalRecord>();
        initialized = false;
        EnsureInitialized();
    }

    public RanchData CaptureData()
    {
        EnsureInitialized();
        foreach (FarmAnimal animal in spawned.Values)
        {
            if (animal != null) animal.Record.position = animal.transform.position;
        }
        return data;
    }

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        if (data == null) data = new RanchData();
        // BF-19: starters only once. An empty ranch no longer gets them again, otherwise selling every animal would give a free herd.
        if (!data.starterAnimalsGiven)
        {
            // Con vật có sẵn vừa được chủ cũ cho ăn sáng nay: hôm nay đã no, con trưởng thành có sẵn trứng / sữa để thu.
            foreach (StarterAnimal starter in starterAnimals)
            {
                AnimalHouse house = FindHouse(starter.houseId);
                if (starter.species == null || house == null) continue;
                AnimalRecord record = NewRecord(starter.species, starter.variant, house, starter.adult);
                record.fedToday = true;
                record.productReady = starter.adult && starter.species.ProductFor(starter.variant, false) != null;
                data.animals.Add(record);
            }
            data.starterAnimalsGiven = true;
        }

        SpawnAll();
        UpdateTroughs();
    }

    // ---------- Ngày mới ----------

    // A new day makes every animal hungry again. Starving does not kill: it only stops growth and products.
    // BF-20: no friendship / petting for farm animals any more (the AnimalRecord fields stay so the save format is unchanged).
    private void HandleNewDay()
    {
        EnsureInitialized();
        foreach (AnimalRecord record in data.animals)
        {
            if (record.fedToday)
            {
                record.ageDays++;          // chỉ lớn vào những ngày được ăn
                record.daysHungry = 0;
            }
            else
            {
                record.daysHungry++;
            }

            record.fedToday = false;
        }

        foreach (FarmAnimal animal in spawned.Values)
        {
            if (animal != null) animal.Refresh();
        }
        UpdateTroughs();
    }

    // ---------- Cho ăn / thu hoạch ----------

    // Cho các con đang đói ăn bằng thức ăn trong túi (theo thứ tự ưu tiên của từng loài). house = null -> cả trang trại.
    public void FeedAll(AnimalHouse house, Vector3 textAt)
    {
        EnsureInitialized();
        Inventory inventory = Inventory.Instance;
        Dictionary<string, int> used = new Dictionary<string, int>();
        HashSet<string> missingFoods = new HashSet<string>();
        int fed = 0, stillHungry = 0;

        foreach (FarmAnimal animal in spawned.Values)
        {
            if (animal == null || !animal.IsHungry || (house != null && animal.House != house)) continue;

            ItemData food = inventory != null ? animal.Species.foods.FirstOrDefault(f => f != null && inventory.GetItemCount(f) > 0) : null;
            if (food == null || !inventory.TryRemoveItem(food, 1))
            {
                stillHungry++;
                if (animal.Species.FavoriteFood != null) missingFoods.Add(ShortName(animal.Species.FavoriteFood));
                continue;
            }

            animal.Feed(food, false);
            fed++;
            string name = ShortName(food);
            used[name] = used.TryGetValue(name, out int n) ? n + 1 : 1;
        }

        if (fed == 0 && stillHungry == 0)
        {
            RanchFeedback.Text(textAt, "Các con vật đều đã no hôm nay", RanchFeedback.Info);
            UpdateTroughs();
            return;
        }

        string missing = missingFoods.Count > 0 ? string.Join(", ", missingFoods) : "thức ăn";
        if (fed == 0)
        {
            RanchFeedback.Text(textAt, $"Không có thức ăn trong túi! Cần {missing}... (mua ở người bán trang trại)", RanchFeedback.Warn);
            return;
        }

        string list = string.Join(", ", used.Select(p => $"{p.Value} {p.Key}"));
        string tail = stillHungry > 0 ? $"\nCòn {stillHungry} con đói - thiếu {missing}" : "";
        RanchFeedback.Text(textAt, $"Đã cho {fed} con ăn ({list}){tail}", stillHungry > 0 ? RanchFeedback.Warn : RanchFeedback.Good);
        // [SFX-HOOK] Play trough/batch feed sound once when at least one animal was fed.
        SFXManager.Instance?.PlayWorld(SFXId.FeedTrough, textAt);
        UpdateTroughs();
    }

    // K: thu trứng / sữa / len của mọi con đã sẵn sàng.
    public void HarvestAll(Vector3 textAt)
    {
        EnsureInitialized();
        Dictionary<string, int> got = new Dictionary<string, int>();
        foreach (FarmAnimal animal in spawned.Values)
        {
            if (animal == null || !animal.IsReadyToHarvest) continue;
            ItemData item = animal.Harvest(false);
            if (item == null) continue;
            string name = ShortName(item);
            got[name] = got.TryGetValue(name, out int n) ? n + 1 : 1;
        }

        if (got.Count == 0)
        {
            bool anyHungry = spawned.Values.Any(a => a != null && a.IsHungry);
            RanchFeedback.Text(textAt, anyHungry ? "Chưa có gì để thu - cho con vật ăn trước (J)" : "Chưa có gì để thu, mai quay lại nhé", RanchFeedback.Info);
            return;
        }
        RanchFeedback.Text(textAt, "Thu được: " + string.Join(", ", got.Select(p => $"{p.Value} {p.Key}")), RanchFeedback.Good);
    }

    // Máng hiện đầy khi mọi con trong chuồng đã được ăn hôm nay.
    public void UpdateTroughs()
    {
        if (data == null) return;
        foreach (AnimalHouse house in houses)
        {
            if (house == null || house.Trough == null) continue;
            int count = CountIn(house.HouseId);
            house.Trough.SetFilled(count > 0 && HungryIn(house.HouseId) == 0);
        }
    }

    // ---------- Thêm con vật ----------

    public int CountIn(string houseId)
    {
        EnsureInitialized();
        return data.animals.Count(a => a.houseId == houseId);
    }

    public int HungryIn(string houseId)
    {
        EnsureInitialized();
        return data.animals.Count(a => a.houseId == houseId && !a.fedToday);
    }

    public bool HasRoom(AnimalHome home)
    {
        return houses.Any(h => h != null && h.Home == home && CountIn(h.HouseId) < h.Capacity);
    }

    public AnimalSpecies SpeciesForPurchase(ItemData item)
    {
        // So theo ItemID giống Inventory.
        return item == null ? null : species.FirstOrDefault(s => s != null && s.purchaseItem != null && s.purchaseItem.ItemID == item.ItemID);
    }

    // BF-19: the species whose live adult item this is (compared by ItemID like Inventory).
    public AnimalSpecies SpeciesForLiveItem(ItemData item)
    {
        return item == null ? null : species.FirstOrDefault(s => s != null && s.liveItem != null && s.liveItem.ItemID == item.ItemID);
    }

    // at = chỗ thả trong bãi (null = chỗ ngẫu nhiên).
    public bool AddAnimal(AnimalSpecies sp, AnimalHouse house, bool adult, int variant = -1, bool fed = false,
        Vector2? at = null, bool wasTamed = false)
    {
        EnsureInitialized();
        if (sp == null || house == null || CountIn(house.HouseId) >= house.Capacity) return false;

        if (variant < 0) variant = Random.Range(0, Mathf.Max(1, sp.variants.Length));
        AnimalRecord record = NewRecord(sp, variant, house, adult);
        record.fedToday = fed;
        record.wasTamed = wasTamed;
        if (at.HasValue) record.position = at.Value;
        data.animals.Add(record);
        Spawn(record);
        UpdateTroughs();
        // [MP-HOOK] Share presentation while the original animal stays in the tamer's ranch.
        if (record.wasTamed) RanchVisibilityNetworkBridge.PublishLocalAnimal(record);
        return true;
    }

    // Con hoang dã đã thuần hoá về chuồng hợp với loài, trưởng thành luôn, hôm nay đã được ăn.
    public bool AdoptWild(AnimalSpecies sp, int variant)
    {
        AnimalHouse house = houses.FirstOrDefault(h => h != null && h.Home == sp.home && CountIn(h.HouseId) < h.Capacity);
        return house != null && AddAnimal(sp, house, true, variant, true, wasTamed: true);
    }

    // ---------- Tiện ích ----------

    // Cho vật phẩm vào túi; túi đầy thì rơi ra đất cạnh con vật.
    public static void GiveItem(ItemData item, int amount, Vector3 at)
    {
        if (item == null || amount <= 0) return;
        Inventory targetInventory = PlayerNetworkAvatar.GetLocalPlayerInventory() ?? Inventory.Instance;
        int left = targetInventory != null ? targetInventory.AddItem(item, amount) : amount;
        if (left > 0 && ItemDropSpawner.Instance != null)
        {
            ItemDropSpawner.Instance.TrySpawnLocalPlayerDrop(item, left, at);
        }
    }

    // "Trứng Gà (Chicken Egg)" -> "Trứng Gà"
    public static string ShortName(ItemData item)
    {
        if (item == null) return "";
        string full = string.IsNullOrEmpty(item.ItemName) ? item.ItemID : item.ItemName;
        int bracket = full.IndexOf(" (");
        return bracket > 0 ? full.Substring(0, bracket) : full;
    }

    private bool InRanchZone(Vector2 point)
    {
        bool any = false;
        Rect zone = default;
        foreach (AnimalHouse house in houses)
        {
            if (house == null) continue;
            Rect pen = house.PenRect;
            if (!any)
            {
                zone = pen;
                any = true;
                continue;
            }
            zone = Rect.MinMaxRect(Mathf.Min(zone.xMin, pen.xMin), Mathf.Min(zone.yMin, pen.yMin), Mathf.Max(zone.xMax, pen.xMax), Mathf.Max(zone.yMax, pen.yMax));
        }
        if (!any) return false;

        float m = quickActionMargin;
        zone = Rect.MinMaxRect(zone.xMin - m, zone.yMin - m, zone.xMax + m, zone.yMax + m * 2f);
        return zone.Contains(point);
    }

    private AnimalRecord NewRecord(AnimalSpecies sp, int variant, AnimalHouse house, bool adult)
    {
        return new AnimalRecord
        {
            id = data.nextAnimalId++,
            speciesId = sp.id,
            variant = variant,
            houseId = house.HouseId,
            friendship = adult ? 300 : 100,
            ageDays = adult ? sp.daysToAdult : 0,
            position = house.RandomPointInPen()
        };
    }

    private void SpawnAll()
    {
        foreach (FarmAnimal animal in spawned.Values)
        {
            if (animal != null) Destroy(animal.gameObject);
        }
        spawned.Clear();
        foreach (AnimalRecord record in data.animals) Spawn(record);
    }

    private void Spawn(AnimalRecord record)
    {
        AnimalSpecies sp = FindSpecies(record.speciesId);
        AnimalHouse house = FindHouse(record.houseId);
        if (sp == null || house == null || animalPrefab == null) return;

        Vector2 position = house.PenRect.Contains(record.position) ? record.position : house.RandomPointInPen();
        FarmAnimal animal = Instantiate(animalPrefab, position, Quaternion.identity, transform);
        animal.Bind(record, sp, house);
        spawned[record.id] = animal;
    }

    internal AnimalSpecies FindSpecies(string id) => species.FirstOrDefault(s => s != null && s.id == id);

    internal AnimalHouse FindHouse(string id) => houses.FirstOrDefault(h => h != null && h.HouseId == id);
}
