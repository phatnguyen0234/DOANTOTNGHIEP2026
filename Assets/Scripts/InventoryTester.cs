using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
#endif

// Script tiện ích hỗ trợ kiểm thử và demo các tính năng của hệ thống Inventory / Hotbar trong Unity Editor / Runtime.
// Tự động nạp danh sách công cụ vào Hotbar (tràn sang túi đồ nếu vượt quá số slot Hotbar) và nạp danh sách vật phẩm stackable.
// DefaultExecutionOrder(120) đảm bảo Start() chạy SAU SaveManager.LoadGame() để không bị ClearAll() ghi đè.
[DefaultExecutionOrder(120)]
public class InventoryTester : MonoBehaviour
{
    [Header("Dependencies")]
    [Tooltip("Tham chiếu tới Inventory chính.")]
    [SerializeField] private Inventory inventory;

    [Tooltip("Tham chiếu tới HotbarController để lấy ô đang active.")]
    [SerializeField] private HotbarController hotbarController;

    [Header("Item Test Data Assets")]
    [Tooltip("Danh sách các công cụ test (Cuốc, Bình tưới, Rìu, Xẻng, Búa, Cần câu,...).")]
    [SerializeField] private List<ItemData> toolList = new List<ItemData>();

    [Tooltip("Danh sách các vật phẩm test có thể stack được (Hạt giống, Nông sản, Tài nguyên, Gỗ, Đá,...).")]
    [SerializeField] private List<ItemData> stackableItemList = new List<ItemData>();

    [Tooltip("Hạt giống Blueberry / BubbleBerry dùng để test bấm phím B (tự tìm nếu để trống).")]
    [SerializeField] private ItemData blueberrySeed;

    [Tooltip("Danh sách các loại phân bón test (tự động load từ Assets/Data/InventoryItem/Fertilizer nếu để trống).")]
    [SerializeField] private List<ItemData> fertilizerList = new List<ItemData>();

    [Header("Test Settings")]
    [Tooltip("Số lượng vật phẩm stack thêm mỗi lần nhấn Q hoặc nạp test ban đầu.")]
    [FormerlySerializedAs("seedAmount")]
    [SerializeField, Min(1)] private int stackableItemAmount = 10;

    [Tooltip("Số lượng phân bón thêm vào mỗi lần bấm phím test.")]
    [SerializeField, Min(1)] private int fertilizerAmount = 10;

    [Tooltip("Tự động thêm công cụ và vật phẩm test khi bắt đầu game.")]
    [FormerlySerializedAs("autoAddToolsOnStart")]
    [SerializeField] private bool autoAddTestDataOnStart = true;

    [Tooltip("Tự động nạp luôn danh sách vật phẩm stackable khi bắt đầu game.")]
    [SerializeField] private bool autoAddStackableItemsOnStart = false;

    [Tooltip("Ưu tiên đưa vật phẩm stackable vào túi đồ (Bag) thay vì các ô trống còn lại trên Hotbar.")]
    [SerializeField] private bool placeStackablesInBagFirst = false;

    [Header("Item Drop Testing")]
    [Tooltip("Phím tắt để thử nghiệm rơi vật phẩm tại vị trí người chơi (Mặc định: G).")]
    [SerializeField] private KeyCode dropTestKey = KeyCode.G;

    [Header("Fertilizer Keybindings")]
    [Tooltip("Phím nạp toàn bộ 9 loại phân bón cùng lúc vào Inventory (Mặc định: F5).")]
    [SerializeField] private KeyCode addAllFertilizersKey = KeyCode.F5;

    [Tooltip("Phím xoay vòng nạp từng loại phân bón lần lượt vào ô đang chọn (Mặc định: V).")]
    [SerializeField] private KeyCode cycleFertilizerKey = KeyCode.V;

    [Tooltip("Bật phím tắt bàn phím số Numpad (Keypad 1 -> 9) để thêm trực tiếp 9 loại phân bón.")]
    [SerializeField] private bool enableNumpadFertilizerKeys = true;

    [Header("Starter Sword (Combat Test)")]
    [Tooltip("Thanh kiếm mặc định thêm vào Hotbar/Inventory nếu người chơi chưa có kiếm (tự tìm Wooden Sword nếu để trống).")]
    [SerializeField] private ItemData starterSword;

    [Tooltip("Tự động đảm bảo có 1 thanh kiếm trong Hotbar/Inventory sau khi SaveManager load xong (không thêm trùng nếu đã có kiếm).")]
    [SerializeField] private bool ensureStarterSwordOnStart = true;

    [Tooltip("Phím tắt thêm nhanh 1 thanh kiếm vào ô trống Hotbar/Inventory (Mặc định: F6).")]
    [SerializeField] private KeyCode addSwordKey = KeyCode.F6;

    #region Legacy Fields (Hỗ trợ tương thích ngược cho Scene/Prefab cũ)
    [HideInInspector] [SerializeField] private ItemData hoe;
    [HideInInspector] [SerializeField] private ItemData wateringCan;
    [HideInInspector] [SerializeField] private ItemData axe;
    [HideInInspector] [SerializeField] private ItemData pickaxe;
    [HideInInspector] [SerializeField] private ItemData shovel;
    [HideInInspector] [SerializeField] private ItemData hammer;
    [HideInInspector] [SerializeField] private ItemData seed;
    #endregion

    #region Properties
    public List<ItemData> ToolList => toolList;
    public List<ItemData> StackableItemList => stackableItemList;
    public List<ItemData> FertilizerList => fertilizerList;
    #endregion

    private void Awake()
    {
        EnsureDependencies();
        MigrateLegacyFields();
        ResolveItems();
    }

    private void Start()
    {
        EnsureDependencies();
        MigrateLegacyFields();
        ResolveItems();

        if (autoAddTestDataOnStart)
        {
            AutoPopulateAllTestData();
        }
        else if (ensureStarterSwordOnStart)
        {
            EnsureStarterSword();
        }

        // Phòng vệ thêm 1 frame sau toàn bộ Start() của Scene (bao gồm SaveManager.LoadGame)
        if (ensureStarterSwordOnStart)
        {
            StartCoroutine(EnsureStarterSwordAfterLoadRoutine());
        }

        EnsureDropComponentsExist();
    }

    private IEnumerator EnsureStarterSwordAfterLoadRoutine()
    {
        yield return null;
        EnsureDependencies();
        ResolveItems();
        EnsureStarterSword();
    }

    private void Update()
    {
        // [MP-HOOK] Gate inventory debug shortcuts.
        if (!GameplayInputGate.CanRead) return;

        // Nhấn phím Q: Thêm hạt giống Carrot (hoặc vật phẩm stackable đầu tiên)
        if (Input.GetKeyDown(KeyCode.Q))
        {
            AddSeed();
        }

        // Nhấn phím B: Thêm hạt giống Blueberry (BubbleBerry)
        if (Input.GetKeyDown(KeyCode.B))
        {
            AddBlueberrySeed();
        }

        // Nhấn phím G: Thử nghiệm ném rơi vật phẩm tại vị trí người chơi
        if (Input.GetKeyDown(dropTestKey))
        {
            TestSpawnDropAtPlayer();
        }

        // Nhấn phím F5 (hoặc addAllFertilizersKey): Thêm toàn bộ 9 loại phân bón
        if (Input.GetKeyDown(addAllFertilizersKey))
        {
            AddAllFertilizers();
        }


        // Nhấn phím V (hoặc cycleFertilizerKey): Xoay vòng thêm từng loại phân bón vào ô đang chọn
        if (Input.GetKeyDown(cycleFertilizerKey))
        {
            AddNextFertilizer();
        }

        // Nhấn phím F6 (hoặc addSwordKey): Thêm nhanh 1 thanh kiếm vào Hotbar/Inventory
        if (addSwordKey != KeyCode.None && Input.GetKeyDown(addSwordKey))
        {
            AddStarterSword(ignoreExistingSword: true);
        }

        // Phím tắt bàn phím số Numpad (Keypad 1 -> 9): Bấm phím nào ra đúng loại phân bón đó
        if (enableNumpadFertilizerKeys)
        {
            if (Input.GetKeyDown(KeyCode.Keypad1)) AddFertilizerByIndex(0);
            else if (Input.GetKeyDown(KeyCode.Keypad2)) AddFertilizerByIndex(1);
            else if (Input.GetKeyDown(KeyCode.Keypad3)) AddFertilizerByIndex(2);
            else if (Input.GetKeyDown(KeyCode.Keypad4)) AddFertilizerByIndex(3);
            else if (Input.GetKeyDown(KeyCode.Keypad5)) AddFertilizerByIndex(4);
            else if (Input.GetKeyDown(KeyCode.Keypad6)) AddFertilizerByIndex(5);
            else if (Input.GetKeyDown(KeyCode.Keypad7)) AddFertilizerByIndex(6);
            else if (Input.GetKeyDown(KeyCode.Keypad8)) AddFertilizerByIndex(7);
            else if (Input.GetKeyDown(KeyCode.Keypad9)) AddFertilizerByIndex(8);
        }
    }

    private void EnsureDependencies()
    {
        if (Inventory.Instance != null)
        {
            inventory = Inventory.Instance;
        }
        else if (inventory == null)
        {
            inventory = FindAnyObjectByType<Inventory>();
        }

        if (hotbarController == null)
        {
            hotbarController = FindAnyObjectByType<HotbarController>();
        }
    }

    #region Auto Add Test Data (Tools First, Overflow to Bag)

    // Tự động nạp toàn bộ dữ liệu test: Ưu tiên công cụ vào Hotbar trước, nếu nhiều hơn thì vào túi đồ; sau đó nạp vật phẩm stackable.
    [ContextMenu("Test Data/Add All Test Data (Tools First, Then Items)")]
    public void AutoPopulateAllTestData()
    {
        AutoAddTools();

        if (ensureStarterSwordOnStart)
        {
            EnsureStarterSword();
        }

        if (autoAddStackableItemsOnStart)
        {
            AutoAddStackableItems();
        }
    }

    // Đảm bảo người chơi có ít nhất 1 thanh kiếm (ưu tiên đặt vào ô trống đầu tiên trên Hotbar, tràn sang Bag nếu đầy).
    // Không thêm trùng nếu trong Inventory đã có bất kỳ thanh kiếm ToolType.Sword nào (kể cả kiếm cấp cao hơn).
    [ContextMenu("Weapons/Ensure Starter Sword (If None)")]
    public void EnsureStarterSword()
    {
        AddStarterSword(ignoreExistingSword: false);
    }

    [ContextMenu("Weapons/Add Starter Sword (Hotbar First)")]
    public void AddStarterSwordContextMenu()
    {
        AddStarterSword(ignoreExistingSword: true);
    }

    public bool AddStarterSword(bool ignoreExistingSword = false)
    {
        EnsureDependencies();
        if (inventory == null)
        {
            Debug.LogWarning("[InventoryTester] Không tìm thấy Inventory để thêm kiếm!", this);
            return false;
        }

        if (!ignoreExistingSword && HasAnySwordInInventory())
        {
            return false;
        }

        ItemData sword = ResolveStarterSword();
        if (sword == null)
        {
            Debug.LogWarning("[InventoryTester] Không tìm thấy ItemData kiếm mặc định (Wooden Sword)!", this);
            return false;
        }

        int hotbarSize = GetHotbarSize();
        int hotbarSlot = FindFirstEmptySlot(0, hotbarSize);
        if (hotbarSlot != -1)
        {
            inventory.AddItemToSlot(hotbarSlot, sword, 1);
            Debug.Log($"<color=green>[InventoryTester] Đã thêm kiếm '{sword.ItemName}' vào Hotbar [Slot {hotbarSlot + 1}].</color>");
            return true;
        }

        int bagSlot = FindFirstEmptySlot(hotbarSize, inventory.Capacity);
        if (bagSlot != -1)
        {
            inventory.AddItemToSlot(bagSlot, sword, 1);
            Debug.Log($"<color=cyan>[InventoryTester] Hotbar đầy. Đã thêm kiếm '{sword.ItemName}' vào Túi đồ [Slot {bagSlot + 1}].</color>");
            return true;
        }

        if (inventory.TryAddItem(sword, 1))
        {
            Debug.Log($"<color=green>[InventoryTester] Đã thêm kiếm '{sword.ItemName}' vào kho đồ.</color>");
            return true;
        }

        Debug.LogWarning($"<color=red>[InventoryTester] Không thể thêm kiếm '{sword.ItemName}', kho đồ đã đầy!</color>");
        return false;
    }

    private bool HasAnySwordInInventory()
    {
        if (inventory == null || inventory.Slots == null) return false;
        for (int i = 0; i < inventory.Slots.Count; i++)
        {
            InventorySlot slot = inventory.Slots[i];
            if (slot != null && !slot.IsEmpty() && slot.ItemData != null && slot.ItemData.ToolType == ToolType.Sword)
            {
                return true;
            }
        }
        return false;
    }

    private ItemData ResolveStarterSword()
    {
        if (starterSword != null) return starterSword;

        if (ItemDatabase.Instance != null)
        {
            ItemData byId = ItemDatabase.Instance.GetItemById("wooden_sword");
            if (byId != null)
            {
                starterSword = byId;
                return starterSword;
            }
        }

#if UNITY_EDITOR
        ItemData editorAsset = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Data/InventoryItem/Weapon/Wooden Sword.asset");
        if (editorAsset != null)
        {
            starterSword = editorAsset;
            return starterSword;
        }
#endif

        ItemData[] loadedItems = Resources.FindObjectsOfTypeAll<ItemData>();
        ItemData fallbackSword = null;
        for (int i = 0; i < loadedItems.Length; i++)
        {
            ItemData item = loadedItems[i];
            if (item == null || item.ToolType != ToolType.Sword) continue;

            if (item.ItemID == "wooden_sword" || item.name.ToLower().Contains("wood"))
            {
                starterSword = item;
                return starterSword;
            }

            if (fallbackSword == null)
            {
                fallbackSword = item;
            }
        }

        starterSword = fallbackSword;
        return starterSword;
    }

    // Đưa danh sách công cụ vào trước. Nếu danh sách nhiều hơn slot trong HotBar thì đưa vào túi đồ inventory.
    [ContextMenu("Tools/Add All Tools (Hotbar First, Overflow to Bag)")]
    public void AutoAddTools()
    {
        EnsureDependencies();
        if (inventory == null)
        {
            Debug.LogWarning("[InventoryTester] Không tìm thấy Inventory để thêm công cụ!", this);
            return;
        }

        int hotbarSize = GetHotbarSize();

        foreach (var tool in toolList)
        {
            if (tool == null) continue;

            // Nếu công cụ này đã có trong Inventory, không thêm lặp lại
            if (inventory.HasItem(tool, 1)) continue;

            // 1. Tìm ô trống trong Hotbar trước (index 0 đến hotbarSize - 1)
            int hotbarSlot = FindFirstEmptySlot(0, hotbarSize);
            if (hotbarSlot != -1)
            {
                inventory.AddItemToSlot(hotbarSlot, tool, 1);
                Debug.Log($"<color=green>[InventoryTester] Đã thêm công cụ '{tool.ItemName}' vào Hotbar [Slot {hotbarSlot + 1}].</color>");
            }
            else
            {
                // 2. Nếu danh sách công cụ nhiều hơn slot trong HotBar thì đưa vào túi đồ inventory (từ hotbarSize trở đi)
                int bagSlot = FindFirstEmptySlot(hotbarSize, inventory.Capacity);
                if (bagSlot != -1)
                {
                    inventory.AddItemToSlot(bagSlot, tool, 1);
                    Debug.Log($"<color=cyan>[InventoryTester] Hotbar đã đầy slot. Đã đưa công cụ '{tool.ItemName}' vào Túi đồ Inventory [Slot {bagSlot + 1}].</color>");
                }
                else
                {
                    // Fallback nếu cả túi đồ cũng kín
                    if (!inventory.TryAddItem(tool, 1))
                    {
                        Debug.LogWarning($"<color=red>[InventoryTester] Không thể thêm công cụ '{tool.ItemName}', toàn bộ kho đồ đã đầy!</color>");
                    }
                }
            }
        }
    }

    // Nạp danh sách vật phẩm stack được vào Inventory
    [ContextMenu("Items/Add All Stackable Items")]
    public void AutoAddStackableItems()
    {
        EnsureDependencies();
        if (inventory == null)
        {
            Debug.LogWarning("[InventoryTester] Không tìm thấy Inventory để thêm vật phẩm!", this);
            return;
        }

        int hotbarSize = GetHotbarSize();

        foreach (var item in stackableItemList)
        {
            if (item == null) continue;

            // Tránh thêm trùng lặp nếu item đã có trong kho khi nạp ban đầu
            if (inventory.HasItem(item, 1)) continue;

            int amount = stackableItemAmount > 0 ? Mathf.Min(stackableItemAmount, item.MaxStack) : item.MaxStack;

            if (placeStackablesInBagFirst)
            {
                int bagSlot = FindFirstEmptySlot(hotbarSize, inventory.Capacity);
                if (bagSlot != -1)
                {
                    inventory.AddItemToSlot(bagSlot, item, amount);
                    Debug.Log($"<color=green>[InventoryTester] Đã thêm vật phẩm '{item.ItemName}' (x{amount}) vào Túi đồ Inventory [Slot {bagSlot + 1}].</color>");
                    continue;
                }
            }

            // Mặc định: Điền vào các ô trống khả dụng còn lại (Hotbar nếu còn, sau đó tràn vào Túi đồ)
            int remaining = inventory.AddItem(item, amount);
            int added = amount - remaining;
            if (added > 0)
            {
                Debug.Log($"<color=green>[InventoryTester] Đã thêm {added}x '{item.ItemName}' vào kho đồ.</color>");
            }
            else
            {
                Debug.LogWarning($"<color=red>[InventoryTester] Kho đồ đã đầy, không thể thêm '{item.ItemName}'!</color>");
            }
        }
    }

    // Alias để giữ tương thích ngược với code/context menu cũ
    [ContextMenu("Tools/Add All Tools to Hotbar")]
    public void AutoAddToolsToHotbar()
    {
        AutoAddTools();
    }

    #endregion

    #region Slot Finding Helpers

    // Lấy số lượng slot của Hotbar (từ HotbarController hoặc mặc định là 10)
    public int GetHotbarSize()
    {
        if (hotbarController == null)
        {
            hotbarController = FindAnyObjectByType<HotbarController>();
        }

        if (hotbarController != null)
        {
            return hotbarController.GetEffectiveHotbarSize();
        }

        return 10;
    }

    // Tìm ô trống đầu tiên trong phạm vi [startIndex, endIndex)
    private int FindFirstEmptySlot(int startIndex, int endIndex)
    {
        if (inventory == null) return -1;

        int max = Mathf.Min(endIndex, inventory.Capacity);
        for (int i = startIndex; i < max; i++)
        {
            InventorySlot slot = inventory.GetSlot(i);
            if (slot != null && slot.IsEmpty())
            {
                return i;
            }
        }

        return -1;
    }

    #endregion

    #region Item Resolution & Migration

    // Tự động chuyển đổi dữ liệu từ các biến cũ (hoe, axe, seed,...) sang 2 danh sách mới nếu danh sách đang rỗng
    private void MigrateLegacyFields()
    {
        if (toolList == null) toolList = new List<ItemData>();
        if (stackableItemList == null) stackableItemList = new List<ItemData>();
        if (fertilizerList == null) fertilizerList = new List<ItemData>();

        ItemData[] legacyTools = new ItemData[] { hoe, wateringCan, axe, pickaxe, shovel, hammer };
        foreach (var legacyTool in legacyTools)
        {
            if (legacyTool != null && !toolList.Contains(legacyTool))
            {
                toolList.Add(legacyTool);
            }
        }

        if (seed != null && !stackableItemList.Contains(seed))
        {
            stackableItemList.Add(seed);
        }
    }

    private void ResolveItems()
    {
#if UNITY_EDITOR
        if (toolList.Count == 0 || stackableItemList.Count == 0 || fertilizerList.Count == 0)
        {
            string[] guids = AssetDatabase.FindAssets("t:ItemData");
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item == null) continue;

                MatchAndAssignItem(item);
            }
        }
#endif

        if (toolList.Count == 0 || stackableItemList.Count == 0 || fertilizerList.Count == 0)
        {
            ItemData[] allItems = Resources.FindObjectsOfTypeAll<ItemData>();
            foreach (var item in allItems)
            {
                if (item == null) continue;
                MatchAndAssignItem(item);
            }
        }
    }

    private void SortFertilizerList()
    {
        if (fertilizerList != null && fertilizerList.Count > 0)
        {
            fertilizerList.Sort((a, b) => a.FertilizerType.CompareTo(b.FertilizerType));
        }
    }

    #region Fertilizer Testing Actions

    private int currentFertilizerIndex = 0;

    private void EnsureFertilizerListReady()
    {
        if (fertilizerList == null || fertilizerList.Count == 0)
        {
            ResolveItems();
        }
    }

    // Thêm toàn bộ các loại phân bón trong Data/InventoryItem/Fertilizer vào Inventory
    [ContextMenu("Fertilizer/Add All 9 Fertilizers")]
    public void AddAllFertilizers()
    {
        EnsureDependencies();
        EnsureFertilizerListReady();
        if (inventory == null) return;

        if (fertilizerList == null || fertilizerList.Count == 0)
        {
            Debug.LogWarning("[InventoryTester] Danh sách phân bón đang rỗng! Hãy kiểm tra Assets/Data/InventoryItem/Fertilizer.", this);
            return;
        }

        int addedCount = 0;
        foreach (var fert in fertilizerList)
        {
            if (fert == null) continue;
            int countToAdd = fertilizerAmount > 0 ? Mathf.Min(fertilizerAmount, fert.MaxStack) : 10;
            int remaining = inventory.AddItem(fert, countToAdd);
            int added = countToAdd - remaining;
            if (added > 0) addedCount++;
        }

        Debug.Log($"<color=green>[InventoryTester] Đã thêm thành công {addedCount}/{fertilizerList.Count} loại phân bón (x{fertilizerAmount}) vào kho đồ.</color>");
    }

    // Xoay vòng thêm từng loại phân bón (bấm phím V liên tục sẽ lần lượt thêm từng loại)
    [ContextMenu("Fertilizer/Add Next Fertilizer (Cycle)")]
    public void AddNextFertilizer()
    {
        EnsureFertilizerListReady();
        if (fertilizerList == null || fertilizerList.Count == 0) return;

        AddFertilizerByIndex(currentFertilizerIndex);
        currentFertilizerIndex = (currentFertilizerIndex + 1) % fertilizerList.Count;
    }

    // Thêm phân bón theo chỉ số index trong danh sách (0 đến 8)
    public void AddFertilizerByIndex(int index, int amount = -1)
    {
        EnsureFertilizerListReady();
        if (fertilizerList == null || fertilizerList.Count == 0)
        {
            Debug.LogWarning("[InventoryTester] Danh sách phân bón đang rỗng! Kiểm tra Assets/Data/InventoryItem/Fertilizer.", this);
            return;
        }

        if (index < 0 || index >= fertilizerList.Count)
        {
            Debug.LogWarning($"[InventoryTester] Chỉ số phân bón không hợp lệ: {index}. Hiện có {fertilizerList.Count} loại.", this);
            return;
        }

        ItemData fert = fertilizerList[index];
        if (fert != null)
        {
            AddFertilizerToInventory(fert, amount);
        }
    }

    // Thêm 1 loại phân bón vào ô đang chọn (nếu trống hoặc cùng loại) hoặc vào ô trống đầu tiên
    public void AddFertilizerToInventory(ItemData fert, int amount = -1)
    {
        if (fert == null) return;
        EnsureDependencies();
        if (inventory == null) return;

        int countToAdd = amount > 0 ? amount : (fertilizerAmount > 0 ? Mathf.Min(fertilizerAmount, fert.MaxStack) : 10);
        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory.GetSlot(activeIndex);
        string fertName = !string.IsNullOrEmpty(fert.ItemName) ? fert.ItemName : fert.name;

        // Nếu ô đang chọn trống hoặc có thể cộng dồn loại phân bón này
        if (slot != null && (slot.IsEmpty() || slot.CanStack(fert)))
        {
            ExecuteAddItemToActiveSlot(fert, countToAdd);
        }
        else
        {
            // Nếu ô đang chọn đã có món khác, tự động thêm vào ô trống đầu tiên trong Inventory
            int remaining = inventory.AddItem(fert, countToAdd);
            int added = countToAdd - remaining;
            if (added > 0)
            {
                Debug.Log($"<color=green>[InventoryTester] Đã thêm {added}x '{fertName}' vào Inventory.</color>");
            }
            else
            {
                Debug.LogWarning($"<color=red>[InventoryTester] Kho đồ đã đầy, không thể thêm '{fertName}'!</color>");
            }
        }
    }

    public void AddFertilizerByType(FertilizerType type)
    {
        EnsureFertilizerListReady();
        ItemData fert = fertilizerList.Find(f => f != null && f.FertilizerType == type);
        if (fert != null)
        {
            AddFertilizerToInventory(fert);
        }
        else
        {
            Debug.LogWarning($"[InventoryTester] Không tìm thấy phân bón loại {type} trong danh sách!", this);
        }
    }

    [ContextMenu("Fertilizer/1. Basic Fertilizer")]
    public void AddBasicFertilizer() => AddFertilizerByType(FertilizerType.BasicFertilizer);

    [ContextMenu("Fertilizer/2. Quality Fertilizer")]
    public void AddQualityFertilizer() => AddFertilizerByType(FertilizerType.QualityFertilizer);

    [ContextMenu("Fertilizer/3. Deluxe Fertilizer")]
    public void AddDeluxeFertilizer() => AddFertilizerByType(FertilizerType.DeluxeFertilizer);

    [ContextMenu("Fertilizer/4. Speed-Gro")]
    public void AddSpeedGro() => AddFertilizerByType(FertilizerType.SpeedGro);

    [ContextMenu("Fertilizer/5. Deluxe Speed-Gro")]
    public void AddDeluxeSpeedGro() => AddFertilizerByType(FertilizerType.DeluxeSpeedGro);

    [ContextMenu("Fertilizer/6. Hyper Speed-Gro")]
    public void AddHyperSpeedGro() => AddFertilizerByType(FertilizerType.HyperSpeedGro);

    [ContextMenu("Fertilizer/7. Basic Retaining Soil")]
    public void AddBasicRetainingSoil() => AddFertilizerByType(FertilizerType.BasicRetainingSoil);

    [ContextMenu("Fertilizer/8. Quality Retaining Soil")]
    public void AddQualityRetainingSoil() => AddFertilizerByType(FertilizerType.QualityRetainingSoil);

    [ContextMenu("Fertilizer/9. Deluxe Retaining Soil")]
    public void AddDeluxeRetainingSoil() => AddFertilizerByType(FertilizerType.DeluxeRetainingSoil);

    #endregion

    private void MatchAndAssignItem(ItemData item)
    {
        if (item == null) return;
        string id = item.ItemID != null ? item.ItemID.ToLower() : "";
        string name = item.name.ToLower();

        bool isTool = item.IsTool || item.ToolType != ToolType.None ||
                      id.Contains("hoe") || name.Contains("hoe") ||
                      id.Contains("water") || name.Contains("water") ||
                      id.Contains("axe") || name.Contains("axe") ||
                      id.Contains("pick") || name.Contains("pick") ||
                      id.Contains("shovel") || name.Contains("shovel") ||
                      id.Contains("hammer") || name.Contains("hammer") ||
                      id.Contains("rod") || name.Contains("rod");

        if (item.IsFertilizer || item.FertilizerType != FertilizerType.None ||
            id.Contains("fertilizer") || id.Contains("retaining") || id.Contains("speed_gro") || id.Contains("speedgro"))
        {
            if (!fertilizerList.Contains(item))
            {
                fertilizerList.Add(item);
                SortFertilizerList();
            }
        }
        else if (isTool)
        {
            if (!toolList.Contains(item))
            {
                toolList.Add(item);
            }
        }
        else if (item.MaxStack > 1 || item.IsSeed || item.IsCrop || item.ItemType == ItemType.Resource)
        {
            if (!stackableItemList.Contains(item))
            {
                stackableItemList.Add(item);
            }
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        MigrateLegacyFields();
        ResolveItems();
    }
#endif

    #endregion

    #region Context Menu & Public Test Actions

    // Lấy vật phẩm stackable đầu tiên (ưu tiên hạt giống seed nếu có)
    private ItemData GetFirstStackableItem()
    {
        if (stackableItemList != null && stackableItemList.Count > 0)
        {
            var seedItem = stackableItemList.Find(x => x != null && x.IsSeed);
            if (seedItem != null) return seedItem;

            var firstValid = stackableItemList.Find(x => x != null);
            if (firstValid != null) return firstValid;
        }

        if (seed != null) return seed;
        return null;
    }

    [ContextMenu("Q. Add Stackable Item to Active Slot")]
    public void AddSeed()
    {
        ItemData itemToAdd = GetFirstStackableItem();
        if (itemToAdd == null)
        {
            Debug.LogError("[InventoryTester] Danh sách vật phẩm stackable đang rỗng!", this);
            return;
        }

        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory != null ? inventory.GetSlot(activeIndex) : null;

        // Nếu ô đang active trống hoặc cùng loại thì thêm thẳng vào ô này
        if (slot != null && (slot.IsEmpty() || slot.CanStack(itemToAdd)))
        {
            ExecuteAddItemToActiveSlot(itemToAdd, stackableItemAmount);
        }
        else
        {
            // Nếu ô đang chọn đã bận (ví dụ đang chọn ô chứa công cụ), tìm ô trống đầu tiên để thêm
            if (inventory != null)
            {
                int remaining = inventory.AddItem(itemToAdd, stackableItemAmount);
                int added = stackableItemAmount - remaining;
                if (added > 0)
                {
                    Debug.Log($"<color=green>[InventoryTester] Ô đang chọn (Slot {activeIndex + 1}) đã có '{slot?.ItemData?.ItemName}', tự động thêm {added}x '{itemToAdd.ItemName}' vào ô trống khả dụng.</color>");
                }
                else
                {
                    Debug.LogWarning($"[InventoryTester] Kho đồ đã đầy, không thể thêm '{itemToAdd.ItemName}'!", this);
                }
            }
        }
    }

    // Lấy ItemData của Blueberry / BubbleBerry (nếu chưa gán sẽ tự động tìm kiếm)
    private ItemData GetBlueberryItem()
    {
        if (blueberrySeed != null) return blueberrySeed;

        if (stackableItemList != null)
        {
            var found = stackableItemList.Find(x => x != null && (
                (!string.IsNullOrEmpty(x.CropId) && x.CropId.ToLower().Contains("berry")) ||
                x.name.ToLower().Contains("berry") ||
                (!string.IsNullOrEmpty(x.ItemID) && x.ItemID.ToLower().Contains("berry")) ||
                (x.CropData != null && !string.IsNullOrEmpty(x.CropData.cropName) && x.CropData.cropName.ToLower().Contains("berry"))
            ));
            if (found != null)
            {
                blueberrySeed = found;
                return blueberrySeed;
            }
        }

#if UNITY_EDITOR
        string[] guids = AssetDatabase.FindAssets("t:ItemData");
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item != null && (
                item.name.ToLower().Contains("bubbleberry") ||
                item.name.ToLower().Contains("blueberry") ||
                (!string.IsNullOrEmpty(item.CropId) && item.CropId.ToLower().Contains("blueberry"))
            ))
            {
                blueberrySeed = item;
                return blueberrySeed;
            }
        }
#endif

        return null;
    }

    [ContextMenu("B. Add Blueberry Seed to Active Slot")]
    public void AddBlueberrySeed()
    {
        ItemData itemToAdd = GetBlueberryItem();
        if (itemToAdd == null)
        {
            Debug.LogError("[InventoryTester] Không tìm thấy ItemData của Blueberry / BubbleBerry! Hãy gán vào trường 'Blueberry Seed' trong Inspector.", this);
            return;
        }

        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory != null ? inventory.GetSlot(activeIndex) : null;

        // Nếu ô đang active trống hoặc cùng loại thì thêm thẳng vào ô này
        if (slot != null && (slot.IsEmpty() || slot.CanStack(itemToAdd)))
        {
            ExecuteAddItemToActiveSlot(itemToAdd, stackableItemAmount);
        }
        else
        {
            // Nếu ô đang chọn đã bận, tự động thêm vào ô trống đầu tiên
            if (inventory != null)
            {
                int remaining = inventory.AddItem(itemToAdd, stackableItemAmount);
                int added = stackableItemAmount - remaining;
                if (added > 0)
                {
                    string itemName = !string.IsNullOrEmpty(itemToAdd.ItemName) ? itemToAdd.ItemName : itemToAdd.name;
                    Debug.Log($"<color=green>[InventoryTester] Ô đang chọn (Slot {activeIndex + 1}) đã có '{slot?.ItemData?.ItemName}', tự động thêm {added}x '{itemName}' vào ô trống khả dụng.</color>");
                }
                else
                {
                    string itemName = !string.IsNullOrEmpty(itemToAdd.ItemName) ? itemToAdd.ItemName : itemToAdd.name;
                    Debug.LogWarning($"[InventoryTester] Kho đồ đã đầy, không thể thêm '{itemName}'!", this);
                }
            }
        }
    }

    [ContextMenu("Tools/Add First Tool to Active Slot")]
    public void AddFirstToolToActiveSlot()
    {
        if (toolList != null && toolList.Count > 0 && toolList[0] != null)
        {
            ExecuteAddItemToActiveSlot(toolList[0], 1);
        }
        else
        {
            Debug.LogWarning("[InventoryTester] Danh sách công cụ đang rỗng!", this);
        }
    }

    [ContextMenu("Tools/Add Hoe to Active Slot")]
    public void AddHoe() => AddToolByType(ToolType.Hoe, "hoe");

    [ContextMenu("Tools/Add Watering Can to Active Slot")]
    public void AddWateringCan() => AddToolByType(ToolType.WateringCan, "water");

    [ContextMenu("Tools/Add Axe to Active Slot")]
    public void AddAxe() => AddToolByType(ToolType.Axe, "axe");

    [ContextMenu("Tools/Add Pickaxe to Active Slot")]
    public void AddPickaxe() => AddToolByType(ToolType.Pickaxe, "pick");

    [ContextMenu("Tools/Add Shovel to Active Slot")]
    public void AddShovel() => AddToolByType(ToolType.Shovel, "shovel");

    private void AddToolByType(ToolType type, string keyword)
    {
        ItemData tool = toolList.Find(t => t != null && (t.ToolType == type || t.name.ToLower().Contains(keyword)));
        if (tool != null)
        {
            ExecuteAddItemToActiveSlot(tool, 1);
        }
        else
        {
            Debug.LogWarning($"[InventoryTester] Không tìm thấy công cụ loại {type} ({keyword}) trong danh sách toolList!", this);
        }
    }

    [ContextMenu("Remove 5 Items from Active Slot")]
    public void RemoveFromActiveSlot(int amount = 5)
    {
        ExecuteRemoveItemFromActiveSlot(amount);
    }

    [ContextMenu("Clear Active Slot")]
    public void ClearActiveSlot()
    {
        if (inventory == null) return;

        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory.GetSlot(activeIndex);

        if (slot == null || slot.IsEmpty())
        {
            Debug.Log($"<color=yellow>[InventoryTester] Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}) vốn đang rỗng.</color>");
            return;
        }

        string removedName = slot.ItemData.ItemName;
        int removedCount = slot.Amount;

        inventory.ClearSlot(activeIndex);
        Debug.Log($"<color=yellow>[InventoryTester] Đã xóa sạch Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}) - Từng chứa {removedCount}x '{removedName}'.</color>");
    }

    [ContextMenu("0. Clear Entire Inventory")]
    public void ClearAll()
    {
        if (inventory == null) return;
        inventory.ClearAll();
        Debug.Log("<color=yellow>[InventoryTester] Đã dọn sạch toàn bộ Inventory.</color>");
    }

    #endregion

    #region Execution Helpers

    private int GetActiveSlotIndex()
    {
        if (hotbarController != null)
        {
            return hotbarController.SelectedSlotIndex;
        }

        return 0;
    }

    private void ExecuteAddItemToActiveSlot(ItemData item, int amount)
    {
        EnsureDependencies();
        if (inventory == null)
        {
            Debug.LogError("[InventoryTester] Chưa gán tham chiếu Inventory!", this);
            return;
        }

        if (item == null)
        {
            Debug.LogError("[InventoryTester] ItemData đang bị null!", this);
            return;
        }

        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory.GetSlot(activeIndex);

        if (slot == null)
        {
            Debug.LogError($"[InventoryTester] Không tìm thấy Slot tại index {activeIndex}!", this);
            return;
        }

        // Kiểm tra nếu ô đang chứa item loại khác
        if (!slot.IsEmpty() && slot.ItemData.ItemID != item.ItemID)
        {
            Debug.LogWarning($"<color=orange>[InventoryTester] Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}) đang chứa '{slot.ItemData.ItemName}'. Không thể thêm '{item.ItemName}' vào ô này!</color>");
            return;
        }

        int remaining = inventory.AddItemToSlot(activeIndex, item, amount);
        int added = amount - remaining;

        if (added > 0)
        {
            Debug.Log($"<color=green>[InventoryTester] Thêm thành công {added}x '{item.ItemName}' vào Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}). Số lượng hiện tại trong ô: {slot.Amount}/{slot.ItemData.MaxStack}.</color>");
        }

        if (remaining > 0)
        {
            Debug.LogWarning($"<color=orange>[InventoryTester] Còn dư {remaining}x '{item.ItemName}' do Slot Hotbar [{activeIndex + 1}] đã đạt MaxStack ({slot.ItemData.MaxStack}).</color>");
        }
    }

    private void ExecuteRemoveItemFromActiveSlot(int amount)
    {
        EnsureDependencies();
        if (inventory == null)
        {
            Debug.LogError("[InventoryTester] Chưa gán tham chiếu Inventory!", this);
            return;
        }

        int activeIndex = GetActiveSlotIndex();
        InventorySlot slot = inventory.GetSlot(activeIndex);

        if (slot == null || slot.IsEmpty())
        {
            Debug.LogWarning($"<color=red>[InventoryTester] Thao tác trừ thất bại! Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}) hiện đang rỗng.</color>");
            return;
        }

        string itemName = slot.ItemData.ItemName;
        int currentAmount = slot.Amount;
        int removed = inventory.RemoveItemFromSlot(activeIndex, amount);

        if (removed > 0)
        {
            int remainingInSlot = slot.IsEmpty() ? 0 : slot.Amount;
            Debug.Log($"<color=cyan>[InventoryTester] Đã trừ {removed}x '{itemName}' khỏi Slot Hotbar [{activeIndex + 1}] (Index {activeIndex}). Còn lại trong ô: {remainingInSlot}.</color>");
        }
    }

    #endregion

    #region Drop Testing & Component Setup

    private ItemData GetDefaultTestItem()
    {
        ItemData item = GetFirstStackableItem();
        if (item != null) return item;

        if (toolList != null && toolList.Count > 0)
        {
            var firstTool = toolList.Find(x => x != null);
            if (firstTool != null) return firstTool;
        }

        return hoe != null ? hoe : null;
    }

    // Tự động đảm bảo scene có sẵn ItemDropSpawner và Player có ItemCollector
    private void EnsureDropComponentsExist()
    {
        if (FindAnyObjectByType<ItemDropSpawner>() == null)
        {
            GameObject spawnerObj = new GameObject("[ItemDropSpawner]");
            spawnerObj.AddComponent<ItemDropSpawner>();
        }

        PlayerMovement player = FindAnyObjectByType<PlayerMovement>();
        if (player != null && player.GetComponent<ItemCollector>() == null)
        {
            player.gameObject.AddComponent<ItemCollector>();
        }
    }

    // Thử nghiệm sinh vật phẩm rơi văng ra gần người chơi
    [ContextMenu("Drops/Test Spawn Drop At Player (Key G)")]
    public void TestSpawnDropAtPlayer()
    {
        PlayerMovement player = FindAnyObjectByType<PlayerMovement>();
        Vector3 spawnPos = player != null ? player.transform.position : transform.position;

        ItemData testItem = GetDefaultTestItem();
        if (testItem == null)
        {
            Debug.LogWarning("[InventoryTester] Không tìm thấy ItemData để test drop!", this);
            return;
        }

        if (ItemDropSpawner.Instance != null)
        {
            ItemDropSpawner.Instance.SpawnDrop(testItem, 2, spawnPos, 1.2f);
            Debug.Log($"<color=green>[InventoryTester] Đã spawn rơi vật phẩm '{testItem.ItemName}' tại {spawnPos} (Phím G).</color>");
        }
    }

    #endregion
}
