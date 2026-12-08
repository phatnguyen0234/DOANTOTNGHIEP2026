using UnityEngine;
using UnityEngine.EventSystems;

public class ItemTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [HideInInspector]
    public ItemData currentItem;

    [HideInInspector]
    public string customTooltipText;

    private bool isPointerOver;

    public void SetTooltipData(ItemData item, string overrideText = null)
    {
        currentItem = item;
        customTooltipText = overrideText;

        if (isPointerOver)
        {
            RefreshTooltip();
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isPointerOver = true;
        RefreshTooltip();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerOver = false;
        if (UITooltipManager.Instance != null)
        {
            UITooltipManager.Instance.HideTooltip();
        }
    }

    private void RefreshTooltip()
    {
        if (UITooltipManager.Instance == null)
            return;

        string label;
        if (!string.IsNullOrEmpty(customTooltipText))
        {
            label = customTooltipText;
        }
        else if (currentItem != null)
        {
            label = currentItem.ItemName;
            if (currentItem.WeaponData != null)
            {
                label += $"\n<size=85%><color=#FFD580>{currentItem.WeaponData.BuildTooltipStatsLine()}</color></size>";
            }
            if (currentItem.MiningToolData != null)
            {
                label += $"\n<size=85%><color=#9EE6FF>{currentItem.MiningToolData.BuildTooltipStatsLine()}</color></size>";
            }
            if (currentItem.EquipmentData != null)
            {
                string eqStats = currentItem.EquipmentData.BuildTooltipStatsLine();
                if (!string.IsNullOrWhiteSpace(eqStats))
                {
                    label += $"\n<size=85%><color=#80FF80>{eqStats}</color></size>";
                }
            }
        }
        else
        {
            label = string.Empty;
        }

        if (!string.IsNullOrEmpty(label))
        {
            UITooltipManager.Instance.ShowTooltip(label);
        }
        else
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