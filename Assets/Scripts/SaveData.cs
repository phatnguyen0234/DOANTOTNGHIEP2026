using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class SaveData 
{
    public PlayerData playerData;
    public CharacterStatsSaveData characterStatsData;
    public InventoryData inventoryData;
    public GameTimeData gameTimeData;
    public FarmData farmData;
    public RanchData ranchData;
    public MineProgressSaveData mineProgressData;
    public CurrentActData currentData;
    public List<ShippingEntry> shippingLedgerEntries;
    // Nội dung các rương (save cũ không có trường này -> danh sách rỗng)
    public List<ChestSaveData> chestData = new List<ChestSaveData>();
}
