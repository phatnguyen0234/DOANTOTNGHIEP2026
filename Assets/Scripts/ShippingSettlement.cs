using System;
using System.Collections.Generic;
using UnityEngine;

public class ShippingSummary
{
    public int farming;
    public int ranch;
    public int mining;
    public int other;
    public int total;
}
public static class ShippingSettlement 
{
    public static event Action<ShippingSummary> OnSettlementCalculated;
    public static void SettleDay()
    {
        List<ShippingEntry> entries = ShippingLedger.Capture();
        if(entries.Count == 0) return;
        ShippingSummary summary = new ShippingSummary();
        foreach(ShippingEntry entry in entries)
        {
            ItemData item = ItemDatabase.Instance.GetItemById(entry.itemID);
            if(item == null) continue;
            int totalValue = item.SellPrice * entry.amount;
            switch (item.ItemType)
            {
                case ItemType.Crop:
                    summary.farming += totalValue;
                    break;
                case ItemType.AnimalProduct:
                    summary.ranch += totalValue;
                    break;
                case ItemType.Resource:
                case ItemType.Material:
                    summary.mining += totalValue;
                    break;
                default:
                    summary.other += totalValue;
                    break;
            }
            summary.total += totalValue;
        }
      //  if(summary.total == 0) return;
        if (summary.total > 0 && PlayerMoney.Instance != null)
        {
            PlayerMoney.Instance.AddMoney(summary.total);
        }
        ShippingLedger.Clear();
        OnSettlementCalculated?.Invoke(summary);
    }
}
