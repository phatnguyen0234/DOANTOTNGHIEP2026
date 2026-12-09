using TMPro;
using UnityEngine;
using UnityEngine.UI;

// HUD tối giản trong Scene Mine.unity (góc trên-trái): chỉ còn thanh HP của Player.
// Thanh HP ẩn cho tới khi tìm thấy PlayerHealth; tự ẩn/hiện qua CanvasGroup khi BlitzyUI.UIManager mở Popup/Inventory.
public class MineHUD : MonoBehaviour
{
    [Header("HUD Root")]
    [SerializeField] private CanvasGroup hudCanvasGroup;

    [Header("Health Bar")]
    [SerializeField] private GameObject hpBarRoot;
    [SerializeField] private Image hpFillImage;
    [SerializeField] private TMP_Text hpText;

    private PlayerHealth boundPlayerHealth;

    public void ConfigureReferences(
        CanvasGroup canvasGroup,
        GameObject healthRoot,
        Image healthFill,
        TMP_Text healthText)
    {
        hudCanvasGroup = canvasGroup;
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

        // Ẩn thanh HP cho tới khi bind được PlayerHealth và nhận giá trị đầu tiên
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

        TryBindPlayerHealth();
    }

    // PlayerHealth có thể được MineSystem gắn muộn hơn HUD -> thử bind lại cho tới khi thành công
    private void Update()
    {
        if (boundPlayerHealth == null)
        {
            TryBindPlayerHealth();
        }
    }

    private void OnDisable()
    {
        BlitzyUI.UIManager.OnAnyScreenActiveChanged -= HandleAnyScreenActiveChanged;
        UnbindPlayerHealth();
    }

    // Cập nhật thanh máu theo PlayerHealth.OnHealthChanged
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

    private void HandleAnyScreenActiveChanged(bool isAnyScreenActive)
    {
        if (hudCanvasGroup == null) return;

        hudCanvasGroup.alpha = isAnyScreenActive ? 0f : 1f;
        hudCanvasGroup.interactable = !isAnyScreenActive;
        hudCanvasGroup.blocksRaycasts = !isAnyScreenActive;
    }
}
