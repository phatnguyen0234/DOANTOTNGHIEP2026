using UnityEngine;

// Con vật nuôi trong trang trại. Chuột phải vào con vật:
//   có sản phẩm -> thu hoạch;  đang đói + cầm đúng thức ăn -> cho ăn;  đang đói + tay không -> nhắc cần ăn gì (hoặc ấn J);
//   already fed -> shows its status (BF-20: no petting; farm animals have no hearts, hearts are only for taming).
// Chỉ sau khi được ăn mới có trứng / sữa; trạng thái thật nằm trong AnimalRecord do RanchManager giữ và lưu.
// BF-19: when the scene has an AnimalActionMenu, a right-click with nothing to harvest opens feed / take out instead.
[RequireComponent(typeof(AnimalMotor))]
public class FarmAnimal : MonoBehaviour, IInteractable
{
    private const float EatSeconds = 2f;
    private static readonly Color HungryTint = new Color(1f, 0.62f, 0.62f);

    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.2f;
    [SerializeField] private AnimalBubble bubble;
    [SerializeField] private CircleCollider2D bodyCollider;
    [SerializeField] private BoxCollider2D clickArea;

    private AnimalMotor motor;
    private HotbarController hotbar;
    private bool wasAdult;
    private float readyAt;          // sản phẩm hiện ra sau khi ăn xong
    private bool revealPending;

    public AnimalRecord Record { get; private set; }
    public AnimalSpecies Species { get; private set; }
    public AnimalHouse House { get; private set; }

    public bool IsHungry => Record != null && !Record.fedToday;
    public bool IsReadyToHarvest => Record != null && Record.productReady && Time.time >= readyAt;
    // BF-19: read by AnimalActionMenu.
    public bool IsAdult => Record != null && Species.IsAdult(Record.ageDays);

    // BF-20: growth status shown in the menu title and when right-clicking a fed animal (replaces the heart count).
    public string GrowthStatus => Record == null ? ""
        : Species.IsAdult(Record.ageDays) ? "đã lớn"
        : $"còn {Species.daysToAdult - Record.ageDays} ngày được ăn nữa thì lớn";

    public string InteractionPrompt
    {
        get
        {
            if (Record == null) return "";
            if (IsReadyToHarvest) return $"Thu {ProductName()}";
            return IsHungry ? $"Cho {Species.displayName} ăn" : Species.displayName;
        }
    }

    private void Awake()
    {
        motor = GetComponent<AnimalMotor>();
    }

    public void Bind(AnimalRecord record, AnimalSpecies species, AnimalHouse house)
    {
        Record = record;
        Species = species;
        House = house;
        wasAdult = species.IsAdult(record.ageDays);
        name = $"{species.displayName} #{record.id}";

        SetupBody();
        if (house != null) motor.SetArea(house.PenRect);
        Refresh();
    }

    // Gọi lại sau ngày mới / khi ăn / khi thu: đổi hình con non -> trưởng thành, cập nhật bong bóng.
    public void Refresh()
    {
        if (Record == null) return;

        bool adult = Species.IsAdult(Record.ageDays);
        if (adult != wasAdult)
        {
            wasAdult = adult;
            SetupBody();
        }

        if (bubble == null) return;
        if (IsReadyToHarvest)
        {
            ItemData product = Species.ProductFor(Record.variant, Record.productLarge);
            bubble.SetPersistent(product != null ? product.Icon : null);
        }
        else if (IsHungry)
        {
            ItemData food = Species.FavoriteFood;
            bubble.SetPersistent(food != null ? food.Icon : RanchFeedback.Heart, HungryTint);
        }
        else
        {
            bubble.SetPersistent(null);
        }
    }

    private void Update()
    {
        if (Record == null) return;

        // Ngủ từ 20h tới 6h sáng.
        TimeManager time = TimeManager.Instance;
        if (time != null) motor.SetSleeping(time.currentHour >= 20f || time.currentHour < 6f);
        Record.position = transform.position;

        if (revealPending && Time.time >= readyAt)
        {
            revealPending = false;
            Refresh();
        }
    }

    public bool CanInteract(GameObject interactor)
    {
        return interactor != null && Record != null
            && Vector2.Distance(interactor.transform.position, transform.position) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        if (RanchManager.Instance != null && RanchManager.Instance.IsHoldingAnimal) return;   // đang cầm con giống: cú bấm dùng để thả con vật

        if (IsReadyToHarvest)
        {
            Harvest(true);
            return;
        }

        // BF-19: feed / take out through the menu; without a menu in the scene the one-click flow below stays.
        if (AnimalActionMenu.Instance != null)
        {
            motor.HoldFacing(interactor.transform.position, 4f);
            AnimalActionMenu.Instance.Open(this, interactor);
            return;
        }

        if (IsHungry)
        {
            ItemData held = HeldItem();
            if (Species.Eats(held))
            {
                if (Inventory.Instance != null && Inventory.Instance.TryRemoveItem(held, 1)) Feed(held, true);
                return;
            }
            motor.HoldFacing(interactor.transform.position, 1f);
            RanchFeedback.Text(transform.position, $"{Species.displayName} đang đói, chưa có gì để thu!\nCầm {FoodNames(3)} rồi chuột phải, hoặc ấn J", RanchFeedback.Warn);
            return;
        }

        ShowStatus(interactor);
    }

    // BF-20 (replaces petting): a fed animal only shows its status; friendship / hearts no longer exist for farm animals.
    private void ShowStatus(GameObject interactor)
    {
        if (Record == null || interactor == null) return;
        motor.HoldFacing(interactor.transform.position, 1.2f);
        RanchFeedback.Text(transform.position, $"{Species.displayName} - hôm nay đã no, {GrowthStatus}", RanchFeedback.Info);
    }

    // BF-19 (menu "Cho ăn"): the held food if this species eats it, otherwise the first of its foods found in the bag.
    public void FeedFromInventory(GameObject interactor)
    {
        if (Record == null) return;
        if (!IsHungry)
        {
            RanchFeedback.Text(transform.position, $"{Species.displayName} hôm nay đã no rồi", RanchFeedback.Info);
            return;
        }

        Inventory inventory = Inventory.Instance;
        ItemData food = HeldItem();
        if (!Species.Eats(food))
        {
            food = null;
            if (inventory != null && Species.foods != null)
            {
                foreach (ItemData candidate in Species.foods)
                {
                    if (candidate == null || inventory.GetItemCount(candidate) <= 0) continue;
                    food = candidate;
                    break;
                }
            }
        }

        if (food != null && inventory != null && inventory.TryRemoveItem(food, 1))
        {
            Feed(food, true);
            return;
        }
        if (interactor != null) motor.HoldFacing(interactor.transform.position, 1f);
        RanchFeedback.Text(transform.position, $"Trong túi không có thức ăn cho {Species.displayName}!\nCần {FoodNames(3)}", RanchFeedback.Warn);
    }

    // Eats 1 portion (already removed from the bag by the caller): fed today; after enough meals a product appears once eating ends.
    // BF-20: no friendship gain and no large products (always the normal product).
    public void Feed(ItemData food, bool announce)
    {
        if (Record == null || Record.fedToday) return;

        Record.fedToday = true;
        ActManager.instance.Action(QuestType.FeedAnimal);
        Record.daysHungry = 0;

        if (Species.IsAdult(Record.ageDays) && !Record.productReady && Species.ProductFor(Record.variant, false) != null)
        {
            Record.fedDays++;
            if (Record.fedDays >= Species.productEveryDays)
            {
                Record.fedDays = 0;
                Record.productReady = true;
                Record.productLarge = false;
                readyAt = Time.time + EatSeconds;
                revealPending = true;
            }
        }

        motor.PlayEat(EatSeconds);
        // [SFX-HOOK] Play eat sound (concurrency/cooldown capped in SFXDatabase).
        SFXManager.Instance?.PlayWorld(SFXId.AnimalEat, transform.position);
        Refresh();
        if (announce) RanchFeedback.Text(transform.position, $"{Species.displayName} ăn {RanchManager.ShortName(food)} ngon lành", RanchFeedback.Good);
    }

    // Thu sản phẩm vào túi (túi đầy thì rơi ra đất). Trả về vật phẩm đã thu, null nếu chưa có.
    public ItemData Harvest(bool announce)
    {
        if (!IsReadyToHarvest) return null;

        ItemData item = Species.ProductFor(Record.variant, Record.productLarge);
        Record.productReady = false;
        Record.productLarge = false;
        if (item != null)
        {
            RanchManager.GiveItem(item, 1, transform.position);

            ActManager.instance.Action(QuestType.CollectProduct);

            // [SFX-HOOK] Play animal harvest sound when product is collected.
            SFXManager.Instance?.PlayWorld(SFXId.AnimalHarvest, transform.position);

            if (announce) RanchFeedback.Text(transform.position, $"+1 {RanchManager.ShortName(item)}", RanchFeedback.Good);
        }
        Refresh();
        return item;
    }

    private string ProductName()
    {
        ItemData item = Species.ProductFor(Record.variant, Record.productLarge);
        return item != null ? RanchManager.ShortName(item) : "sản phẩm";
    }

    private string FoodNames(int max)
    {
        string names = "";
        int count = 0;
        foreach (ItemData food in Species.foods)
        {
            if (food == null || count >= max) continue;
            names += (count > 0 ? " / " : "") + RanchManager.ShortName(food);
            count++;
        }
        return count > 0 ? names : "thức ăn";
    }

    private ItemData HeldItem()
    {
        if (hotbar == null) hotbar = FindAnyObjectByType<HotbarController>();
        InventorySlot slot = hotbar != null ? hotbar.SelectedSlot : null;
        return slot != null && !slot.IsEmpty() ? slot.ItemData : null;
    }

    // Hình + tốc độ + bán kính dò vật cản theo tuổi; collider chân và vùng click khớp với hình.
    private void SetupBody()
    {
        float radius = Species.colliderRadius * (wasAdult ? 1f : 0.7f);
        motor.Setup(Species.FramesFor(Record.variant, wasAdult), Species.framesPerSecond, Species.moveSpeed * (wasAdult ? 1f : 1.15f), radius);

        if (bodyCollider != null)
        {
            bodyCollider.isTrigger = true;
            bodyCollider.radius = radius;
            bodyCollider.offset = new Vector2(0f, radius);
        }
        Sprite sprite = motor.CurrentSprite;
        if (clickArea != null && sprite != null)
        {
            Vector2 size = sprite.bounds.size;
            clickArea.size = new Vector2(size.x * 0.7f, size.y * 0.7f);
            clickArea.offset = new Vector2(0f, size.y * 0.4f);
            if (bubble != null) bubble.SetHeight(size.y * 0.75f);
        }
    }
}
