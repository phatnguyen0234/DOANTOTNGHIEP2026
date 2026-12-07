using TMPro;
using UnityEngine;
using UnityEngine.UI;

// HUD gọn nhẹ trong Scene Mine.unity (góc trên-trái).
// Hiển thị số tầng, tên bản đồ, mục tiêu hiện tại và thanh HP (tự ẩn nếu chưa có PlayerHealth ở Phase 4).
// Tự ẩn/hiện đồng bộ qua CanvasGroup khi BlitzyUI.UIManager mở Popup/Inventory.
public class MineHUD : MonoBehaviour
{
    [Header("HUD Elements")]
    [SerializeField] private CanvasGroup hudCanvasGroup;
    [SerializeField] private TMP_Text floorText;
    [SerializeField] private TMP_Text mapNameText;
    [SerializeField] private TMP_Text objectiveText;

    [Header("Optional Health Bar (Phase 4)")]
    [SerializeField] private GameObject hpBarRoot;
    [SerializeField] private Image hpFillImage;
    [SerializeField] private TMP_Text hpText;

    private MineSystem boundMineSystem;
    private PlayerHealth boundPlayerHealth;

    public void ConfigureReferences(
        CanvasGroup canvasGroup,
        TMP_Text floor,
        TMP_Text mapName,
        TMP_Text objective,
        GameObject healthRoot = null,
        Image healthFill = null,
        TMP_Text healthText = null)
    {
        hudCanvasGroup = canvasGroup;
        floorText = floor;
        mapNameText = mapName;
        objectiveText = objective;
        hpBarRoot = healthRoot;
        hpFillImage = healthFill;
        hpText = healthText;
    }

    private void Awake()
    {
        if (hudCanvasGroup == null)
        {
            hudCanvasGroup = GetComponent<CanvasGroup>();
        }

        // Mặc định ẩn thanh HP cho tới khi Phase 4 (PlayerHealth) gọi SetHealth
        if (hpBarRoot != null)
        {
            hpBarRoot.SetActive(false);
        }
    }

    private void OnEnable()
    {
        BlitzyUI.UIManager.OnAnyScreenActiveChanged += HandleAnyScreenActiveChanged;
        if (BlitzyUI.UIManager.Instance != null)
        {
            HandleAnyScreenActiveChanged(BlitzyUI.UIManager.Instance.HasActiveScreens);
        }

        TryBindMineSystem();
        TryBindPlayerHealth();
    }

    private void Start()
    {
        TryBindMineSystem();
        TryBindPlayerHealth();
        if (boundMineSystem != null && boundMineSystem.Session != null)
        {
            HandleFloorStatusChanged(boundMineSystem.BuildCurrentFloorStatus());
        }
    }

    private void OnDisable()
    {
        BlitzyUI.UIManager.OnAnyScreenActiveChanged -= HandleAnyScreenActiveChanged;
        UnbindMineSystem();
        UnbindPlayerHealth();
    }

    private void OnDestroy()
    {
        BlitzyUI.UIManager.OnAnyScreenActiveChanged -= HandleAnyScreenActiveChanged;
        UnbindMineSystem();
        UnbindPlayerHealth();
    }

    // API mở cho Phase 4 (PlayerHealth.OnHealthChanged) cập nhật thanh máu
    public void SetHealth(int currentHp, int maxHp)
    {
        if (hpBarRoot != null && !hpBarRoot.activeSelf)
        {
            hpBarRoot.SetActive(true);
        }

        float ratio = maxHp > 0 ? Mathf.Clamp01((float)currentHp / maxHp) : 0f;
        if (hpFillImage != null)
        {
            hpFillImage.fillAmount = ratio;
        }

        if (hpText != null)
        {
            hpText.text = $"HP {Mathf.Max(0, currentHp)}/{Mathf.Max(1, maxHp)}";
        }
    }

    private void TryBindMineSystem()
    {
        if (boundMineSystem != null) return;

        boundMineSystem = MineSystem.Instance != null
            ? MineSystem.Instance
            : FindAnyObjectByType<MineSystem>();

        if (boundMineSystem != null)
        {
            boundMineSystem.OnFloorStatusChanged -= HandleFloorStatusChanged;
            boundMineSystem.OnFloorStatusChanged += HandleFloorStatusChanged;
            boundMineSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundMineSystem.OnFloorLoaded += HandleFloorLoaded;
        }
    }

    private void UnbindMineSystem()
    {
        if (boundMineSystem != null)
        {
            boundMineSystem.OnFloorStatusChanged -= HandleFloorStatusChanged;
            boundMineSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundMineSystem = null;
        }
    }

    private void TryBindPlayerHealth()
    {
        if (boundPlayerHealth != null) return;

        boundPlayerHealth = PlayerHealth.Instance != null
            ? PlayerHealth.Instance
            : (PlayerMovement.instance != null ? PlayerMovement.instance.GetComponent<PlayerHealth>() : null);

        if (boundPlayerHealth != null)
        {
            boundPlayerHealth.OnHealthChanged -= SetHealth;
            boundPlayerHealth.OnHealthChanged += SetHealth;
            SetHealth(boundPlayerHealth.CurrentHp, boundPlayerHealth.MaxHp);
        }
    }

    private void UnbindPlayerHealth()
    {
        if (boundPlayerHealth != null)
        {
            boundPlayerHealth.OnHealthChanged -= SetHealth;
            boundPlayerHealth = null;
        }
    }

    private void HandleFloorLoaded(int floorNumber, MineFloorData floorData)
    {
        TryBindPlayerHealth();
    }

    private void HandleFloorStatusChanged(MineFloorStatus status)
    {
        if (floorText != null)
        {
            floorText.text = $"Tầng {status.FloorNumber} / {status.MaxFloorNumber}";
        }

        if (mapNameText != null)
        {
            mapNameText.text = string.IsNullOrEmpty(status.MapDisplayName)
                ? "Hầm Mỏ"
                : status.MapDisplayName;
        }

        if (objectiveText != null)
        {
            if (status.ExitSpawned)
            {
                objectiveText.text = "<color=#80FF80>Lối xuống đã mở!</color>";
            }
            else if (status.FloorType == MineFloorType.ClearEnemies)
            {
                objectiveText.text = $"<color=#FF9980>Tiêu diệt quái: còn {status.AliveEnemies}</color>";
            }
            else if (status.FloorType == MineFloorType.Reward)
            {
                objectiveText.text = "<color=#FFD54F>Tầng thưởng – Mở rương phần thưởng!</color>";
            }
            else if (status.FloorType == MineFloorType.Safe)
            {
                objectiveText.text = "<color=#80D8FF>Tầng an toàn – Mốc thang máy</color>";
            }
            else
            {
                objectiveText.text = $"Tìm lối xuống (Đá còn: {status.RemainingRocks})";
            }
        }
    }

    private void HandleAnyScreenActiveChanged(bool isAnyScreenActive)
    {
        if (hudCanvasGroup == null) return;

        hudCanvasGroup.alpha = isAnyScreenActive ? 0f : 1f;
        hudCanvasGroup.interactable = !isAnyScreenActive;
        hudCanvasGroup.blocksRaycasts = !isAnyScreenActive;
    }
}
