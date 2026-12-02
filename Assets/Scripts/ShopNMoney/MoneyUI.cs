using TMPro;
using UnityEngine;

public class MoneyUI : MonoBehaviour
{
    [SerializeField] private PlayerMoney playerMoney;
    [SerializeField] private TextMeshProUGUI moneyText;

    private void OnEnable()
    {
        PlayerMoney.OnMoneyChanged += UpdateMoneyDisplay;
    }

    private void OnDisable()
    {
        PlayerMoney.OnMoneyChanged -= UpdateMoneyDisplay;
    }

    private void UpdateMoneyDisplay(int currentMoney)
    {
        if (moneyText != null)
        {
            moneyText.text = currentMoney.ToString() + " G";
        }
    }
}