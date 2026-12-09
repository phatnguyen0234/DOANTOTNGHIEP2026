using System;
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
}
