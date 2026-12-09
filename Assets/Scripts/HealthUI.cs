using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Thanh HP dọc đặt cạnh thanh Stamina (cùng kiểu với StaminaUI).
// Lắng nghe PlayerHealth.OnHealthChanged; Player là persistent nên luôn lấy qua PlayerHealth.Instance,
// và thử bind lại mỗi frame cho tới khi Player/PlayerHealth sẵn sàng (PlayerHealth có thể được gắn muộn ở Mine).
public class HealthUI : MonoBehaviour
{
    [SerializeField] private Image fillImage;
    [SerializeField] private TextMeshProUGUI text;
    [SerializeField] private float slide = 5f;
    [SerializeField] private Gradient gradient;

    private PlayerHealth boundHealth;
    private float targetFillAmount = 1f;

    // Dùng bởi Editor tool khi nhân bản thanh Stamina thành thanh HP
    public void ConfigureReferences(Image fill, TextMeshProUGUI label, Gradient colorGradient)
    {
        fillImage = fill;
        text = label;
        gradient = colorGradient;
    }

    private void OnEnable()
    {
        TryBindHealth(snapFill: true);
    }

    private void OnDisable()
    {
        UnbindHealth();
    }

    private void Update()
    {
        if (boundHealth == null)
        {
            TryBindHealth(snapFill: true);
        }

        if (fillImage == null) return;

        fillImage.fillAmount = Mathf.MoveTowards(fillImage.fillAmount, targetFillAmount, slide * Time.deltaTime);
        if (gradient != null)
        {
            fillImage.color = gradient.Evaluate(fillImage.fillAmount);
        }
    }

    private void TryBindHealth(bool snapFill)
    {
        if (boundHealth != null) return;

        boundHealth = PlayerHealth.Instance != null
            ? PlayerHealth.Instance
            : (PlayerMovement.instance != null ? PlayerMovement.instance.GetComponent<PlayerHealth>() : null);

        if (boundHealth == null) return;

        boundHealth.OnHealthChanged -= HandleHealthChanged;
        boundHealth.OnHealthChanged += HandleHealthChanged;
        HandleHealthChanged(boundHealth.CurrentHp, boundHealth.MaxHp);

        if (snapFill && fillImage != null)
        {
            fillImage.fillAmount = targetFillAmount;
        }
    }

    private void UnbindHealth()
    {
        if (boundHealth != null)
        {
            boundHealth.OnHealthChanged -= HandleHealthChanged;
            boundHealth = null;
        }
    }

    private void HandleHealthChanged(int current, int max)
    {
        targetFillAmount = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;

        if (text != null)
        {
            // Hiển thị dạng %; làm tròn lên để còn chút máu không bị hiện 0% (0% chỉ khi đã hết máu)
            int percent = current > 0 ? Mathf.Clamp(Mathf.CeilToInt(targetFillAmount * 100f), 1, 100) : 0;
            text.text = $"{percent}%";
        }
    }
}
