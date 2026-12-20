using UnityEngine;

// Đại diện cho thực thể Rương đồ (Chest) trong thế giới game.
// Quản lý trạng thái mở/đóng nắp, hình ảnh hiển thị, kiểm tra cự ly tương tác với người chơi.
// Tích hợp với IInteractable để nhận lệnh tương tác từ InteractController.
// Nội dung rương được giữ qua ChestStorage (đổi scene) và SaveManager (save.json).
// DefaultExecutionOrder(50): Start() chạy sau SaveManager.Start() (LoadGame) để nạp đúng dữ liệu đã lưu.
[DefaultExecutionOrder(50)]
[RequireComponent(typeof(Inventory), typeof(Collider2D))]
public class Chest : MonoBehaviour, IInteractable
{
    [Header("Chest Identification")]
    [Tooltip("Mã định danh duy nhất của rương phục vụ Save/Load. Để trống sẽ tự tạo từ tên scene + vị trí (ổn định nếu không dời rương).")]
    [SerializeField] private string chestId = "";

    [Tooltip("Tên hiển thị trên tiêu đề giao diện khi mở rương.")]
    [SerializeField] private string chestName = "Rương Đồ";

    [Header("Dependencies")]
    [Tooltip("Inventory gắn liền với rương này để lưu trữ vật phẩm.")]
    [SerializeField] private Inventory chestInventory;

    [Header("Visual Settings")]
    [Tooltip("SpriteRenderer hiển thị hình ảnh của rương.")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Tooltip("Sprite hiển thị khi rương đang mở nắp.")]
    [SerializeField] private Sprite openSprite;

    [Tooltip("Sprite hiển thị khi rương đang đóng nắp.")]
    [SerializeField] private Sprite closedSprite;

    [Header("Interaction Settings")]
    [Tooltip("Khoảng cách tối đa người chơi có thể đứng tương tác và duy trì mở rương.")]
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.5f;

    private GameObject currentInteractor;
    private bool isOpen = false;
    // [MP-HOOK] Cached network bridge for multiplayer anti-race lock and slot sync
    private ChestNetworkBehaviour _networkBehaviour;
    private bool placedChest;
    public bool IsRetired { get; private set; }
    public bool IsPlacedChest => placedChest || (_networkBehaviour != null &&
        _networkBehaviour.NetworkObject != null && _networkBehaviour.NetworkObject.IsSceneObject == false &&
        TryGetComponent<PlaceableStructure>(out var structure) && structure.StructureType == PlaceableStructureType.Chest);

    #region Properties

    public string ChestId => chestId;
    public string ChestName => chestName;
    public Inventory Inventory => chestInventory;
    public bool IsOpen => isOpen;

    public string InteractionPrompt => $"Mở {chestName}";

    #endregion

    private void Awake()
    {
        ResolveReferences();
        // [MP-HOOK] Resolve optional ChestNetworkBehaviour without altering singleplayer setup
        _networkBehaviour = GetComponent<ChestNetworkBehaviour>();

        // ID phải giống nhau giữa các lần chạy (GUID ngẫu nhiên làm mất liên kết với dữ liệu đã lưu)
        if (string.IsNullOrWhiteSpace(chestId))
        {
            chestId = BuildDeterministicId();
        }

        if (chestInventory != null)
        {
            chestInventory.SetAsPlayerInventory(false);
        }

    }

    private void Start()
    {
        // [MP-HOOK] Placed chests use a placement identity and initialize before network spawn.
        if (!IsPlacedChest)
        {
            ChestStorage.Register(this);
            ChestStorage.TryRestore(this);
        }

        // Đăng ký sau khi nạp xong để mọi thay đổi về sau đều được chụp lại vào ChestStorage
        if (chestInventory != null)
        {
            chestInventory.OnInventoryChanged -= HandleInventoryChanged;
            chestInventory.OnInventoryChanged += HandleInventoryChanged;
        }
    }

    private void OnDestroy()
    {
        if (chestInventory != null)
        {
            chestInventory.OnInventoryChanged -= HandleInventoryChanged;
        }

        ChestStorage.Unregister(this);
    }

    private void HandleInventoryChanged()
    {
        ChestStorage.Store(this);
    }

    // Tạo ID từ tên scene + vị trí (làm tròn 0.01) khi chưa đặt chestId trong Inspector
    private string BuildDeterministicId()
    {
        Vector3 pos = transform.position;
        return $"{gameObject.scene.name}@{Mathf.RoundToInt(pos.x * 100f)},{Mathf.RoundToInt(pos.y * 100f)}";
    }

    private void OnValidate()
    {
        ResolveReferences();
    }

    private void ResolveReferences()
    {
        if (chestInventory == null)
        {
            chestInventory = GetComponent<Inventory>();
        }

        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }
    }

    private void Update()
    {
        // Tự động đóng rương nếu người chơi di chuyển ra quá xa
        if (isOpen && currentInteractor != null)
        {
            float distance = Vector2.Distance(currentInteractor.transform.position, transform.position);
            if (distance > maxInteractDistance)
            {
                if (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.GetScreen(BlitzyUI.ScreenIds.Chest) != null)
                {
                    BlitzyUI.UIManager.Instance.QueuePopTo(BlitzyUI.ScreenIds.Chest, include: true);
                }
                else if (ChestUI.Instance != null && ChestUI.Instance.CurrentChest == this)
                {
                    ChestUI.Instance.CloseChest();
                }
                else
                {
                    OnChestClosed();
                }
            }
        }
    }

    #region IInteractable Implementation

    public bool CanInteract(GameObject interactor)
    {
        if (IsRetired || interactor == null) return false;
        return Vector2.Distance(interactor.transform.position, transform.position) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;

        // [MP-HOOK] Redirect open flow through server anti-race lock when networked
        if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening && _networkBehaviour != null && _networkBehaviour.IsSpawned)
        {
            _networkBehaviour.RequestOpen(interactor);
            return;
        }

        currentInteractor = interactor;
        isOpen = true;

        UpdateVisual(true);
        // [SFX-HOOK] Play chest open sound once on transition to open.
        SFXManager.Instance?.PlayWorld(SFXId.ChestOpen, transform.position);

        if (BlitzyUI.UIManager.Instance != null)
        {
            var data = new BlitzyUI.Screen.Data();
            data.Add("chest", this);
            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.Chest, data);
        }
        else if (ChestUI.Instance != null)
        {
            ChestUI.Instance.OpenChest(this);
        }
        else
        {
            Debug.LogWarning("[Chest] Không tìm thấy UIManager hay ChestUI trong Scene!", this);
        }
    }

    #endregion

    // Được gọi bởi ChestUI khi người chơi đóng rương
    public void OnChestClosed()
    {
        bool wasOpen = isOpen;
        ChestStorage.Store(this);
        isOpen = false;
        currentInteractor = null;
        UpdateVisual(false);
        // [SFX-HOOK] Play chest close sound only if transitioning from open to closed.
        if (wasOpen)
        {
            SFXManager.Instance?.PlayWorldNetworked(SFXId.ChestClose, transform.position);
        }

        // [MP-HOOK] Release server anti-race lock when chest UI closes in multiplayer
        if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening && _networkBehaviour != null && _networkBehaviour.IsSpawned)
        {
            _networkBehaviour.NotifyClosed();
        }
    }

    private void UpdateVisual(bool open)
    {
        if (spriteRenderer == null) return;

        if (open && openSprite != null)
        {
            spriteRenderer.sprite = openSprite;
        }
        else if (!open && closedSprite != null)
        {
            spriteRenderer.sprite = closedSprite;
        }
    }

    // [MP-HOOK] Opens the chest UI after server approves the anti-race lock
    public void OpenChestFromNetwork(GameObject interactor)
    {
        bool wasOpen = isOpen;
        currentInteractor = interactor;
        isOpen = true;
        UpdateVisual(true);
        // [SFX-HOOK] Play chest open sound once when server approves open.
        if (!wasOpen)
        {
            SFXManager.Instance?.PlayWorldNetworked(SFXId.ChestOpen, transform.position);
        }

        if (BlitzyUI.UIManager.Instance != null)
        {
            var data = new BlitzyUI.Screen.Data();
            data.Add("chest", this);
            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.Chest, data);
        }
        else if (ChestUI.Instance != null)
        {
            ChestUI.Instance.OpenChest(this);
        }
    }

    // [MP-HOOK] Updates chest lid visual from replicated NetworkVariable state
    public void ApplyNetworkVisual(bool open)
    {
        UpdateVisual(open);
    }

    // [MP-HOOK] A fresh placement never restores the inventory of an older chest at this cell.
    public void InitializePlacement(string placementId, bool restore)
    {
        placedChest = true;
        chestId = placementId;
        chestInventory.ClearAll();
        if (restore) ChestStorage.TryRestore(this);
        ChestStorage.Register(this);
    }

    // [MP-HOOK] Retire before closing UI so a late save or close cannot recreate the record.
    public void RetirePlacement()
    {
        IsRetired = true;
        ChestStorage.ForgetPlacement(this);
        chestInventory.ClearAll();
        ChestUI.Instance?.CloseRemovedChest(this);
    }
}
