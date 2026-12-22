using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ShopManager : MonoBehaviour
{
    public static ShopManager instance { get; private set; }

    public bool IsShopOpen
    {
        get
        {
            if (BlitzyUI.UIManager.Instance != null)
            {
                var screen = BlitzyUI.UIManager.Instance.GetScreen(BlitzyUI.ScreenIds.Shop);
                return screen != null && screen.gameObject.activeSelf;
            }
            return shopUIPanel != null && shopUIPanel.activeSelf;
        }
    }

    public ShopNPC CurrentShopNpc { get; private set; }

    [Header("Dependencies")]
    [SerializeField] private Inventory playerInventory;
    [SerializeField] private PlayerMoney playerMoney;

    [Header("UI Generation")]
    [SerializeField] private GameObject shopUIPanel;
    [SerializeField] private ScrollRect shopScrollRect; // Drag ShopUI here in Inspector
    [SerializeField] private ShopSlotUI shopSlotPrefab;
    [SerializeField] private Transform shopContentContainer;

    private List<ShopItem> currentShopItems = new();
    private readonly List<ShopSlotUI> activeUIElements = new();

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        ResolveDependencies();
    }

    private void ResolveDependencies()
    {
        bool isNetListening = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening;
        // [MP-HOOK] Rebind playerInventory to the local owning player's Inventory in multiplayer.
        Inventory localNetInv = isNetListening ? PlayerNetworkAvatar.GetLocalPlayerInventory() : null;
        if (localNetInv != null)
        {
            playerInventory = localNetInv;
        }
        else if (playerInventory == null || !playerInventory.gameObject.activeInHierarchy || !playerInventory.IsPlayerInventory)
        {
            playerInventory = Inventory.Instance ?? FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        }

        // [MP-HOOK] Rebind if playerMoney is null, points to inactive legacy Player, or belongs to a remote player
        if (playerMoney == null || !playerMoney.gameObject.activeInHierarchy || (isNetListening && !playerMoney.IsOwner))
        {
            playerMoney = PlayerMoney.Instance ?? (isNetListening ? null : FindFirstObjectByType<PlayerMoney>());
        }
    }

    private void Start()
    {
        if (shopUIPanel != null)
        {
            shopUIPanel.SetActive(false);
        }
    }

    private void Update()
    {
        if (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.handleEscapeKey)
            return;

        // [MP-HOOK] Gate the local close shortcut and keep UI button events available.
        if (IsShopOpen && GameplayInputGate.CanRead && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseShop();
        }
    }

    //public void OpenShop(ShopNPC shopNpc, List<ShopItem> shopItems)
    //{
    //    CurrentShopNpc = shopNpc;

    //    currentShopItems = shopItems;

    //    GenerateShopUI();

    //    shopUIPanel.SetActive(true);

    //    Debug.Log("[Shop] Shop opened");
    //}

    public void OpenShop(ShopNPC shopNpc, List<ShopItem> shopItems)
    {
        CurrentShopNpc = shopNpc;
        currentShopItems = shopItems != null ? shopItems : new List<ShopItem>();

        if (BlitzyUI.UIManager.Instance != null)
        {
            if (IsShopOpen && ShopScreen.Instance != null)
            {
                ShopScreen.Instance.RefreshShop(shopNpc, currentShopItems);
                return;
            }

            var data = new BlitzyUI.Screen.Data();
            data.Add("npc", shopNpc);
            data.Add("items", currentShopItems);
            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.Shop, data);
            return;
        }

        GenerateShopUI(shopContentContainer);

        if (shopUIPanel != null)
        {
            shopUIPanel.SetActive(true);
        }

        // Reset scroll position to the top whenever the shop opens
        if (shopScrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            shopScrollRect.verticalNormalizedPosition = 1f;
        }

        Debug.Log("[Shop] Shop opened");
    }

    public void CloseShop()
    {
        if (BlitzyUI.UIManager.Instance != null)
        {
            BlitzyUI.UIManager.Instance.QueuePopTo(BlitzyUI.ScreenIds.Shop, include: true);
            CurrentShopNpc = null;
            return;
        }

        if (shopUIPanel != null)
        {
            shopUIPanel.SetActive(false);
        }

        CurrentShopNpc = null;

        Debug.Log("[Shop] Shop closed");
    }

    public void OnShopScreenClosed()
    {
        CurrentShopNpc = null;
        Debug.Log("[Shop] Shop screen closed");
    }

    public void GenerateShopUI(Transform container = null, List<ShopItem> overrideItems = null)
    {
        Transform targetContainer = container != null ? container : shopContentContainer;
        if (targetContainer == null) return;

        if (overrideItems != null)
        {
            currentShopItems = overrideItems;
        }

        if (shopSlotPrefab == null)
        {
            shopSlotPrefab = Resources.Load<ShopSlotUI>("Prefabs/Shop/ShopSlot");
        }

        foreach (Transform child in targetContainer)
        {
            Destroy(child.gameObject);
        }

        activeUIElements.Clear();

        if (shopSlotPrefab == null)
        {
            Debug.LogError("[ShopManager] Không tìm thấy shopSlotPrefab!");
            return;
        }

        for (int i = 0; i < currentShopItems.Count; i++)
        {
            ShopSlotUI newSlot = Instantiate(shopSlotPrefab, targetContainer);
            newSlot.Setup(this, i, currentShopItems[i]);
            activeUIElements.Add(newSlot);
        }
    }

    //public void AttemptBuyItem(int index)
    //{
    //    if (index < 0 || index >= currentShopItems.Count)
    //        return;

    //    ShopItem itemToBuy = currentShopItems[index];

    //    if (itemToBuy.stock <= 0)
    //        return;

    //    if (playerMoney.CurrentMoney < itemToBuy.itemData.BuyPrice)
    //    {
    //        Debug.LogWarning("[Shop] You don't have enough money!");
    //        return;
    //    }

    //    if (!playerInventory.CanAddItem(itemToBuy.itemData, 1))
    //    {
    //        Debug.LogWarning("[Shop] Full bag!");
    //        return;
    //    }

    //    playerMoney.TrySpendMoney(itemToBuy.itemData.BuyPrice);

    //    playerInventory.TryAddItem(itemToBuy.itemData, 1);

    //    itemToBuy.stock--;

    //    Debug.Log(
    //        $"[Shop] Bought {itemToBuy.itemData.ItemName}. Remaining stock: {itemToBuy.stock}");

    //    activeUIElements[index].RefreshUI();
    //}


    // --2 HAM DUOI THAY THE ATTEMPTBUYITEM, DE GIUP CHO CODE DE QUAN LY HON, VA DE THEM CAC TINH NANG MULTIPLAYER SAU NAY--
    // Call this from ShopSlotUI instead of AttemptBuyItem directly
    public void RequestBuyItem(int index)
    {
        ResolveDependencies();

        if (index < 0 || index >= currentShopItems.Count)
            return;

        ShopItem itemToBuy = currentShopItems[index];

        // Client-side pre-validation (prevents unnecessary network traffic later)
        if (itemToBuy.IsSoldOut ||
    playerMoney == null || playerMoney.CurrentMoney < itemToBuy.itemData.BuyPrice ||
    playerInventory == null || !playerInventory.CanAddItem(itemToBuy.itemData, 1))
        {
            // [SFX-HOOK] Play error sound on rejected shop purchase.
            SFXManager.Instance?.PlayError();
            return;
        }

        // In Singleplayer: Execute immediately.
        // In Multiplayer: Replace this call with RequestBuyServerRpc(index).
        ExecuteBuyTransaction(index);
    }

    // [SERVER AUTHORITY] In Multiplayer, this logic runs exclusively on the Server
    private void ExecuteBuyTransaction(int index)
    {
        ResolveDependencies();

        if (index < 0 || index >= currentShopItems.Count)
            return;

        ShopItem itemToBuy = currentShopItems[index];

        // Authoritative validation
        if (itemToBuy.IsSoldOut)
            return;

        if (playerMoney == null || playerMoney.CurrentMoney < itemToBuy.itemData.BuyPrice)
        {
            Debug.LogWarning("[Shop] You don't have enough money!");
            return;
        }

        if (playerInventory == null || !playerInventory.CanAddItem(itemToBuy.itemData, 1))
        {
            Debug.LogWarning("[Shop] Full bag!");
            return;
        }

        bool isNetListening = Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening;
        if (isNetListening)
        {
            if (CurrentShopNpc != null && ShopNetworkBridge.Instance != null && ShopNetworkBridge.Instance.IsSpawned)
            {
                ShopNetworkBridge.Instance.RequestBuyItem(
                    CurrentShopNpc.NpcName,
                    itemToBuy.cycleType,
                    itemToBuy.itemData.ItemID);
            }
            else
            {
                Debug.LogWarning("[ShopManager] Cannot purchase in multiplayer: ShopNetworkBridge is missing or not spawned.");
                SFXManager.Instance?.PlayError();
            }
            return;
        }

        // Offline / Singleplayer fallback: commit state changes locally.
        if (!playerMoney.TrySpendMoney(itemToBuy.itemData.BuyPrice))
        {
            SFXManager.Instance?.PlayError();
            return;
        }

        if (!playerInventory.TryAddItem(itemToBuy.itemData, 1))
        {
            playerMoney.AddMoney(itemToBuy.itemData.BuyPrice);
            SFXManager.Instance?.PlayError();
            return;
        }

        if (!itemToBuy.IsUnlimited)
        {
            itemToBuy.stock--;
        }

        OnTransactionCompleted(index);
        // [SFX-HOOK] Play purchase sound after confirmed transaction (local buyer only).
        SFXManager.Instance?.PlayLocal(SFXId.ShopBuy);

        // Re-evaluate material-gated items in case buying this item unlocked new stock
        if (CurrentShopNpc != null)
        {
            CurrentShopNpc.SyncObtainedMaterialsFromInventory();
        }
    }

    public void RefreshOpenShopSlots()
    {
        for (int i = 0; i < activeUIElements.Count; i++)
        {
            if (activeUIElements[i] != null)
            {
                activeUIElements[i].RefreshUI();
            }
        }
    }

    private void OnTransactionCompleted(int index)
    {
        if (index >= 0 && index < activeUIElements.Count && activeUIElements[index] != null)
        {
            activeUIElements[index].RefreshUI();
        }
    }
}