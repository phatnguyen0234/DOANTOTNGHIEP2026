using System;
using TMPro;
using UnityEngine;

public class ShippingSummaryUI : MonoBehaviour
{
    [SerializeField] private TMP_Text farmingText;
    [SerializeField] private TMP_Text ranchText;
    [SerializeField] private TMP_Text miningText;
    [SerializeField] private TMP_Text otherText;
    [SerializeField] private TMP_Text totalText;
    [SerializeField] private CanvasGroup canvasGroup;
    public static bool IsShowing { get; private set; }

    private void Awake()
    {
        Hide();
    }

    private void OnEnable()
    {
        ShippingSettlement.OnSettlementCalculated += ShowSummary;
    }

    private void OnDisable()
    {
        ShippingSettlement.OnSettlementCalculated -= ShowSummary;
        Hide();
    }

    private void ShowSummary(ShippingSummary summary)
    {
        farmingText.text = $"{summary.farming}G";
        ranchText.text = $"{summary.ranch}G";
        miningText.text = $"{summary.mining}G";
        otherText.text = $"{summary.other}G";
        totalText.text = $"{summary.total}G";
        Show();
    }

    private void Hide()
    {
        canvasGroup.alpha = 0;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;
        IsShowing = false;
    }

    private void Show()
    {
        canvasGroup.alpha = 1;
        canvasGroup.interactable = true;
        canvasGroup.blocksRaycasts = true;
        IsShowing = true;
    }

    public void OnCloseButtonClicked()
    {
        Hide();
    }
}
