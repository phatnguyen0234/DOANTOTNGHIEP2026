using System;
using System.Collections.Generic;
using UnityEngine;


[Serializable]
public class ShippingEntry
{
    public string itemID;
    public int amount;
}


public static class ShippingLedger 
{
    static List<ShippingEntry> entries = new List<ShippingEntry>();
    private static bool loaded = false;
    public static void Add(string itemID, int amount)
    {
        foreach(ShippingEntry ent in entries)
        {
            if (ent.itemID == itemID)
            {
                ent.amount += amount;
                return;
            }
        }
        ShippingEntry entry = new ShippingEntry();
        entry.itemID = itemID;
        entry.amount = amount;
        entries.Add(entry);
    }

    public static void Clear()
    {
        entries.Clear();
    }

    public static List<ShippingEntry> Capture()
    {
        return entries;
    }

    public static void Load(List<ShippingEntry> loadedEntries)
    {
        if (loaded == true) return;
        loaded = true;
        if (loadedEntries == null) return;
        entries = loadedEntries;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ReResetStaticState()
    {
        loaded = false;
        entries.Clear();
    }
}
