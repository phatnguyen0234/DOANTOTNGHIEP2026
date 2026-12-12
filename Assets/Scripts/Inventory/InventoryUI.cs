using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using BlitzyUI;

[RequireComponent(typeof(Canvas))]
public class InventoryUI : BlitzyUI.Screen
{
    [SerializeField] private bool isPlayerBagUI = true;
    public bool IsPlayerBagUI { get => isPlayerBagUI; set => isPlayerBagUI = value; }

    [Header("Inventory & UI References")]
    [SerializeField] private Inventory inventory;

    [Header("Slot Containers")]
    [SerializeField] private Transform hotbarSlotContainer;
    [SerializeField] private Transform mainSlotContainer;
    [SerializeField, Min(1)] private int hotbarSize = 10;
    [SerializeField] private InventorySlotUI slotPrefab;

    [Header("Bag Toggle Settings")]
    [SerializeField] private GameObject bagPanel;
    [SerializeField] private bool startOpen = false;

    [Header("Hotbar UI Reference")]
    [SerializeField] private GameObject hotbarUI;

    [Header("Drag & Drop Settings")]
    [SerializeField] private Canvas rootCanvas;

    private const int DragGhostSortingOrder = 95;

    private readonly List<InventorySlotUI> slotUIList = new List<InventorySlotUI>();
    private bool isInitialized = false;

    private Image dragGhostImage;
    private TextMeshProUGUI dragGhostAmountText;
    private RectTransform dragGhostRect;
    private CanvasGroup dragGhostCanvasGroup;
    private Canvas dragGhostCanvas;

    public static InventoryUI Instance { get; private set; }
    public static event Action<bool> OnBagToggled;

    public Inventory Inventory => inventory;
    public bool IsOpen => bagPanel != null ? bagPanel.activeSelf : gameObject.activeSelf;
    public Transform HotbarSlotContainer => hotbarSlotContainer;
    public Transform MainSlotContainer => mainSlotContainer;
    public int HotbarSize => hotbarSize;

    #region Unity Lifecycle

    private bool IsNonPlayerOrCraftingGrid()
    {
        if (!isPlayerBagUI) return true;
        if (inventory != null && !inventory.IsPlayerInventory) return true;
        CraftingScreen parentCrafting = GetComponentInParent<CraftingScreen>(true);
        if (parentCrafting != null && parentCrafting.GridInventoryUI == this) return true;
        return false;
    }

    private void Awake()
    {
        // Any InventoryUI nested in the crafting screen (grid or mirrored bag) must never become the main bag Instance.
        bool isSubContainerUI = IsNonPlayerOrCraftingGrid() || GetComponentInParent<CraftingScreen>(true) != null;

        if (Instance == null && !isSubContainerUI)
        {
            Instance = this;
        }

        if (bagPanel == null)
        {
            bagPanel = gameObject;
        }

        ResolveHotbarUI();

        if (rootCanvas == null)
        {
            rootCanvas = GetComponent<Canvas>();
            if (rootCanvas == null)
            {
                rootCanvas = GetComponentInParent<Canvas>();
            }
        }

        if (rootCanvas != null && rootCanvas.GetComponent<GraphicRaycaster>() == null)
        {
            rootCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }
    }

    private void Start()
    {
        Initialize();
    }

    private void OnDestroy()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnEnable()
    {
        ResolveInventory();

        if (isInitialized)
        {
            RefreshAllSlots();
        }
    }

    private void OnDisable()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
        }
    }

    #endregion

    #region BlitzyUI.Screen Lifecycle

    public override void OnSetup()
    {
        if (!IsNonPlayerOrCraftingGrid())
        {
            Instance = this;
        }
        keepCached = true;

        if (bagPanel == null)
        {
            bagPanel = gameObject;
        }

        if (rootCanvas == null)
        {
            rootCanvas = GetComponent<Canvas>();
            if (rootCanvas == null)
            {
                rootCanvas = GetComponentInParent<Canvas>();
            }
        }

        ResolveInventory();
        ResolveHotbarUI();
        Initialize();
    }

    public override void OnPush(Data data)
    {
        ResolveInventory();
        ResolveRootCanvas();
        if (!isInitialized)
        {
            Initialize();
        }
        OpenBagInternal();
        PushFinished();
    }

    public override void OnPop()
    {
        CloseBagInternal();
        PopFinished();
    }

    public override void OnFocus()
    {
        RefreshAllSlots();
        RefreshCharacterPanel();
    }

    public override void OnFocusLost()
    {
        EndDragging();
    }

    #endregion

    #region Inventory Binding & Visibility Control

    // [MP-HOOK] Explicitly bind this UI to a specific Inventory (e.g., Crafting 3x3 grid or Chest)
    public void BindInventory(Inventory targetInventory)
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
        }

        inventory = targetInventory;

        if (inventory != null)
        {
            isPlayerBagUI = inventory.IsPlayerInventory;
            inventory.OnInventoryChanged -= RefreshAllSlots;
            inventory.OnInventoryChanged += RefreshAllSlots;
        }

        if (inventory == null)
        {
            return;
        }

        if (!isInitialized || slotUIList.Count != inventory.Capacity)
        {
            isInitialized = false;
            Initialize();
        }
        else
        {
            for (int i = 0; i < slotUIList.Count; i++)
            {
                if (slotUIList[i] != null)
                {
                    slotUIList[i].Setup(i, inventory, this);
                }
            }
            RefreshAllSlots();
        }
    }

    private void ResolveInventory()
    {
        if (IsNonPlayerOrCraftingGrid())
        {
            if (inventory != null)
            {
                inventory.OnInventoryChanged -= RefreshAllSlots;
                inventory.OnInventoryChanged += RefreshAllSlots;
            }
            return;
        }

        // [MP-HOOK] Always unify player Bag UI with the active player Inventory.Instance.
        Inventory targetInventory = Inventory.Instance;
        if (targetInventory == null)
        {
            Inventory candidate = FindFirstObjectByType<Inventory>();
            if (candidate != null && candidate.IsPlayerInventory)
            {
                targetInventory = candidate;
            }
        }

        if (targetInventory != null && inventory != targetInventory)
        {
            if (inventory != null)
            {
                inventory.OnInventoryChanged -= RefreshAllSlots;
            }

            inventory = targetInventory;

            if (isInitialized && slotUIList.Count == inventory.Capacity)
            {
                for (int i = 0; i < slotUIList.Count; i++)
                {
                    if (slotUIList[i] != null)
                    {
                        slotUIList[i].Setup(i, inventory, this);
                    }
                }
            }
            else if (isInitialized)
            {
                isInitialized = false;
            }
        }

        if (inventory != null)
        {
            inventory.OnInventoryChanged -= RefreshAllSlots;
            inventory.OnInventoryChanged += RefreshAllSlots;
        }
    }

    private void ResolveRootCanvas()
    {
        if (rootCanvas == null)
        {
            rootCanvas = GetComponent<Canvas>();
            if (rootCanvas == null)
            {
                rootCanvas = GetComponentInParent<Canvas>();
            }
            if (rootCanvas == null && UIManager.Instance != null)
            {
                rootCanvas = UIManager.Instance.rootCanvas;
            }
        }
    }

    private void ResolveHotbarUI()
    {
        if (hotbarUI == null)
        {
            HotbarUI hb = FindAnyObjectByType<HotbarUI>(FindObjectsInactive.Include);
            if (hb != null)
            {
                hotbarUI = hb.gameObject;
            }
        }
    }

    public void ToggleBag()
    {
        if (UIManager.Instance != null)
        {
            if (IsOpen) CloseBag();
            else OpenBag();
        }
        else
        {
            if (IsOpen) CloseBagInternal();
            else OpenBagInternal();
        }
    }

    public void OpenBag()
    {
        if (UIManager.Instance != null)
        {
            if (UIManager.Instance.GetScreen(ScreenIds.Inventory) == null)
            {
                UIManager.Instance.QueuePush(ScreenIds.Inventory);
            }
        }
        else
        {
            OpenBagInternal();
        }
    }

    public void CloseBag()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePopTo(ScreenIds.Inventory, include: true);
        }
        else
        {
            CloseBagInternal();
        }
    }

    private void OpenBagInternal()
    {
        if (transform.parent != null && !transform.parent.gameObject.activeSelf)
        {
            transform.parent.gameObject.SetActive(true);
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        GameObject target = bagPanel != null ? bagPanel : gameObject;
        if (!target.activeSelf)
        {
            target.SetActive(true);
        }

        ResolveHotbarUI();
        if (UIManager.Instance == null && hotbarUI != null && hotbarUI.activeSelf)
        {
            hotbarUI.SetActive(false);
        }

        RefreshAllSlots();
        RefreshCharacterPanel();
        OnBagToggled?.Invoke(true);
    }

    private void RefreshCharacterPanel()
    {
        if (CharacterScreen.Instance != null && CharacterScreen.Instance.IsOpen)
        {
            CharacterScreen.Instance.Refresh();
        }
    }

    private void CloseBagInternal()
    {
        EndDragging();
        UITooltipManager.HideTooltipSafe();

        GameObject target = bagPanel != null ? bagPanel : gameObject;
        if (target.activeSelf)
        {
            target.SetActive(false);
        }

        ResolveHotbarUI();
        if (UIManager.Instance == null && hotbarUI != null && !hotbarUI.activeSelf)
        {
            hotbarUI.SetActive(true);
        }

        OnBagToggled?.Invoke(false);
    }

    #endregion

    #region UI Setup & Generation

    public void Initialize()
    {
        if (isInitialized) return;

        ResolveInventory();

        if (inventory == null)
        {
            return;
        }

        if (hotbarSlotContainer == null && mainSlotContainer == null)
        {
            Debug.LogError("[InventoryUI] Missing hotbarSlotContainer or mainSlotContainer reference!", this);
            return;
        }

        if (slotPrefab == null)
        {
            slotPrefab = Resources.Load<InventorySlotUI>("Prefabs/SlotPrefab");
            if (slotPrefab == null)
            {
                Debug.LogError("[InventoryUI] Missing slotPrefab reference!", this);
                return;
            }
        }

        if (rootCanvas == null)
        {
            rootCanvas = GetComponent<Canvas>();
            if (rootCanvas == null)
            {
                rootCanvas = GetComponentInParent<Canvas>();
            }
        }

        CreateSlots();
        isInitialized = true;
        RefreshAllSlots();
    }

    private static void ClearContainerImmediate(Transform container)
    {
        if (container == null) return;
        for (int i = container.childCount - 1; i >= 0; i--)
        {
            Transform child = container.GetChild(i);
            child.SetParent(null, false);
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private void CreateSlots()
    {
        ClearContainerImmediate(hotbarSlotContainer);

        if (mainSlotContainer != null && mainSlotContainer != hotbarSlotContainer)
        {
            ClearContainerImmediate(mainSlotContainer);
        }

        slotUIList.Clear();

        int effectiveHotbarCount = Mathf.Clamp(hotbarSize, 0, inventory.Capacity);

        for (int i = 0; i < inventory.Capacity; i++)
        {
            Transform targetContainer;
            if (i < effectiveHotbarCount && hotbarSlotContainer != null)
            {
                targetContainer = hotbarSlotContainer;
            }
            else
            {
                targetContainer = mainSlotContainer != null ? mainSlotContainer : hotbarSlotContainer;
            }

            if (targetContainer == null)
            {
                Debug.LogError($"[InventoryUI] No valid container for Slot Index {i}!", this);
                continue;
            }

            InventorySlotUI slotUI = Instantiate(slotPrefab, targetContainer);
            slotUI.gameObject.SetActive(true);
            slotUI.enabled = true;
            slotUI.EnsureActive();
            slotUI.Setup(i, inventory, this);
            slotUIList.Add(slotUI);
        }
    }

    #endregion

    #region UI Refresh

    public void RefreshAllSlots()
    {
        if (inventory == null || slotUIList == null || slotUIList.Count == 0)
            return;

        for (int i = 0; i < slotUIList.Count; i++)
        {
            if (i < inventory.Capacity)
            {
                InventorySlot slotData = inventory.GetSlot(i);
                slotUIList[i].Refresh(slotData);
            }
        }
    }

    #endregion

    #region Drag & Drop Management

    public bool HasItemInSlot(int slotIndex)
    {
        if (inventory == null || !inventory.IsValidIndex(slotIndex))
            return false;

        InventorySlot slot = inventory.GetSlot(slotIndex);
        return slot != null && !slot.IsEmpty();
    }

    public void StartDragging(Sprite icon, int amount, PointerEventData eventData)
    {
        if (icon == null) return;
        EnsureDragGhost();

        if (dragGhostImage != null)
        {
            dragGhostImage.sprite = icon;
            dragGhostImage.raycastTarget = false;

            if (dragGhostCanvasGroup != null)
            {
                dragGhostCanvasGroup.blocksRaycasts = false;
                dragGhostCanvasGroup.interactable = false;
            }

            if (dragGhostAmountText != null)
            {
                dragGhostAmountText.text = amount > 1 ? amount.ToString() : "";
            }

            dragGhostImage.gameObject.SetActive(true);

            // Áp dụng overrideSorting sau khi active để DragGhost luôn nổi trên mọi BlitzyUI.Screen (CharacterScreen, ChestScreen, CraftingScreen...)
            if (dragGhostCanvas != null)
            {
                dragGhostCanvas.overrideSorting = true;
                dragGhostCanvas.sortingOrder = DragGhostSortingOrder;
            }

            dragGhostRect.SetAsLastSibling();

            UpdateDragPosition(eventData);
        }
    }

    public void StartDragging(int slotIndex, PointerEventData eventData)
    {
        if (!HasItemInSlot(slotIndex)) return;

        InventorySlot slot = inventory.GetSlot(slotIndex);
        if (slot != null && slot.ItemData != null)
        {
            StartDragging(slot.ItemData.Icon, slot.Amount, eventData);
        }
    }

    public void OnDragging(PointerEventData eventData)
    {
        UpdateDragPosition(eventData);
    }

    public void EndDragging()
    {
        if (dragGhostImage != null)
        {
            dragGhostImage.gameObject.SetActive(false);
        }

        RefreshAllSlots();
        RefreshCharacterPanel();
    }

    public void HandleDrop(int fromSlotIndex, int toSlotIndex)
    {
        if (inventory == null || fromSlotIndex == toSlotIndex)
            return;

        inventory.MoveOrSwapSlots(fromSlotIndex, toSlotIndex);
    }

    private void EnsureDragGhost()
    {
        if (dragGhostImage != null) return;

        ResolveRootCanvas();
        Transform parentTransform = rootCanvas != null ? rootCanvas.transform : transform;

        GameObject ghostObj = new GameObject("Inventory_DragGhost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup), typeof(Canvas));
        ghostObj.transform.SetParent(parentTransform, false);

        dragGhostCanvas = ghostObj.GetComponent<Canvas>();
        dragGhostCanvas.overrideSorting = true;
        dragGhostCanvas.sortingOrder = DragGhostSortingOrder;

        dragGhostImage = ghostObj.GetComponent<Image>();
        dragGhostImage.raycastTarget = false;
        dragGhostImage.color = Color.white;

        dragGhostCanvasGroup = ghostObj.GetComponent<CanvasGroup>();
        dragGhostCanvasGroup.blocksRaycasts = false;
        dragGhostCanvasGroup.interactable = false;

        dragGhostRect = ghostObj.GetComponent<RectTransform>();
        dragGhostRect.pivot = new Vector2(0.5f, 0.5f);
        dragGhostRect.sizeDelta = new Vector2(50f, 50f);

        GameObject textObj = new GameObject("DragAmountText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObj.transform.SetParent(ghostObj.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = new Vector2(1, 0);
        textRect.anchorMax = new Vector2(1, 0);
        textRect.pivot = new Vector2(1, 0);
        textRect.anchoredPosition = new Vector2(0, 0);
        textRect.sizeDelta = new Vector2(50f, 30f);

        dragGhostAmountText = textObj.GetComponent<TextMeshProUGUI>();
        dragGhostAmountText.fontSize = 16;
        dragGhostAmountText.alignment = TextAlignmentOptions.BottomRight;
        dragGhostAmountText.raycastTarget = false;
        dragGhostAmountText.enableWordWrapping = false;

        if (dragGhostAmountText.fontMaterial != null)
        {
            dragGhostAmountText.fontMaterial.EnableKeyword("OUTLINE_ON");
            dragGhostAmountText.outlineWidth = 0.2f;
            dragGhostAmountText.outlineColor = Color.black;
        }

        ghostObj.SetActive(false);
    }

    private void UpdateDragPosition(PointerEventData eventData)
    {
        ResolveRootCanvas();
        if (dragGhostRect == null || rootCanvas == null) return;

        if (rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
        {
            dragGhostRect.position = eventData.position;
        }
        else
        {
            Camera eventCamera = eventData.pressEventCamera ?? rootCanvas.worldCamera ?? Camera.main;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                rootCanvas.transform as RectTransform,
                eventData.position,
                eventCamera,
                out Vector2 localPos))
            {
                dragGhostRect.localPosition = localPos;
            }
        }
    }

    #endregion
}