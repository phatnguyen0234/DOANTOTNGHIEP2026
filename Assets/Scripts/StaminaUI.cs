using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

public class StaminaUI : MonoBehaviour
{
    [SerializeField] private Image energyImage;
    [SerializeField] private TextMeshProUGUI text;
    [SerializeField] private float slide = 5f;
    [SerializeField] private Gradient gradient;
    private float targetFillAmount;
    // [MP-HOOK] Track lazy binding when local PlayerStamina spawns after boot
    private bool _isBound;

    private void OnEnable()
    {
        PlayerStamina.onStaminaChanged += HandleStaminaChange;
    }

    private void OnDisable()
    {
        PlayerStamina.onStaminaChanged -= HandleStaminaChange;
    }

    private void Start()
    {
        TryBindStamina();
    }

    private void Update()
    {
        if (!_isBound)
        {
            TryBindStamina();
        }
        energyImage.fillAmount = Mathf.MoveTowards(energyImage.fillAmount, targetFillAmount, slide * Time.deltaTime);
        energyImage.color = gradient.Evaluate(energyImage.fillAmount);
    }

    // [MP-HOOK] Safe lazy binding for when local PlayerStamina spawns after Scene boot
    private void TryBindStamina()
    {
        if (PlayerStamina.Instance == null) return;
        float current = PlayerStamina.Instance.CurrentStamina;
        float max = PlayerStamina.Instance.Max;
        HandleStaminaChange(current, max);
        energyImage.fillAmount = Mathf.Clamp01(current / max);
        _isBound = true;
    }

    private void HandleStaminaChange(float current, float max)
    {
        targetFillAmount = Mathf.Clamp01(current / max);
        int currentInt = Mathf.Max(0, Mathf.RoundToInt(current));
        int maxInt = Mathf.RoundToInt(max);
        text.text = $"{currentInt}/{maxInt}";
     //   gradient.Evaluate(targetFillAmount);
    }
}
