using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// Hiển thị một dòng chỉ số trong CharacterInventoryPanel và bật Tooltip phân rã nguồn gốc khi hover.
public class CharacterStatRowUI : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private TMP_Text labelText;
    [SerializeField] private TMP_Text valueText;

    private string tooltipContent;
    private bool isPointerOver;

    public void Configure(TMP_Text label, TMP_Text value)
    {
        labelText = label;
        valueText = value;
    }

    public void Bind(string label, string formattedValue, string breakdownTooltip)
    {
        if (labelText != null)
        {
            labelText.text = label;
        }

        if (valueText != null)
        {
            valueText.text = formattedValue;
        }

        tooltipContent = breakdownTooltip;

        if (isPointerOver && UITooltipManager.Instance != null && !string.IsNullOrEmpty(tooltipContent))
        {
            UITooltipManager.Instance.ShowTooltip(tooltipContent);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
        if (UITooltipManager.Instance != null && !string.IsNullOrEmpty(tooltipContent))
        {
            UITooltipManager.Instance.ShowTooltip(tooltipContent);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
        if (UITooltipManager.Instance != null)
        {
            UITooltipManager.Instance.HideTooltip();
        }
    }

    private void OnDisable()
    {
        isPointerOver = false;
        if (UITooltipManager.Instance != null)
        {
            UITooltipManager.Instance.HideTooltip();
        }
    }
}
