using NUnit.Framework;
using System.IO;
using UnityEngine;
using System.Collections.Generic;

public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance { get; private set; }
    private string savepath => Path.Combine(Application.persistentDataPath, "save.json");
    public SaveData saveData;
    public List<ItemData> itemDatabase = new List<ItemData>();
    void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        LoadGame();
    }

    private void OnApplicationQuit()
    {
        SaveGame();
    }

    public void SaveGame()
    {
      //  GameObject player = GameObject.FindWithTag("Player");
        saveData.playerData = new PlayerData(PlayerMovement.instance.transform.position, PlayerMovement.instance.lastDirection, PlayerStamina.Instance.CurrentStamina, PlayerStamina.Instance.Max);

        if(Inventory.Instance != null)
        {
            List<InventorySlotData> slotDataList = new List<InventorySlotData>();
            for(int i = 0; i < Inventory.Instance.Slots.Count; i++)
            {
                InventorySlot slot = Inventory.Instance.GetSlot(i);
                if(!slot.IsEmpty())
                {
                    slotDataList.Add(new InventorySlotData(i, slot.ItemData.ItemID, slot.Amount));
                }
            }
            saveData.inventoryData = new InventoryData(Inventory.Instance.Capacity, slotDataList);
        }
        
        if(TimeManager.Instance != null)
        {
            saveData.gameTimeData = new GameTimeData(TimeManager.Instance.currentHour, TimeManager.Instance.currentDay, TimeManager.Instance.currentSeason);
        }

        if(SoilManager.Instance != null)
        {
            saveData.farmData = SoilManager.Instance.currentFarmData;
        }

        if (RanchManager.Instance != null) saveData.ranchData = RanchManager.Instance.CaptureData();

        string json = JsonUtility.ToJson(saveData, true);
        File.WriteAllText(savepath, json);
    }

    public void LoadGame()
    {
        if(!File.Exists(savepath))
        {
            return;
        }

        string json = File.ReadAllText(savepath);
        saveData = JsonUtility.FromJson<SaveData>(json);

        // TODO [Mining Phase 5]: Tạm tắt cơ chế giữ phiên Mine khi quay về Main
        // bool preserveMineSession = MineTransitionContext.IsReturningFromMine;

        GameObject player = PlayerMovement.instance != null
            ? PlayerMovement.instance.gameObject
            : GameObject.FindWithTag("Player");
        if (player != null)
        {
            player.transform.position = saveData.playerData.position;
        }
        if (PlayerMovement.instance != null)
        {
            PlayerMovement.instance.lastDirection = saveData.playerData.lastDirection;
        }
        // if (!preserveMineSession && PlayerStamina.Instance != null)
        if (PlayerStamina.Instance != null)
        {
            PlayerStamina.Instance.LoadStamina(saveData.playerData.currentStamina, saveData.playerData.maxStamina);
        }

        // if (!preserveMineSession && Inventory.Instance != null && saveData.inventoryData != null)
        if (Inventory.Instance != null && saveData.inventoryData != null)
        {
            Inventory.Instance.ClearAll();
            foreach(InventorySlotData slotData in saveData.inventoryData.slots)
            {
                ItemData itemData = ItemDatabase.Instance.GetItemById(slotData.itemId);
                if (itemData != null)
                {
                    Inventory.Instance.AddItemToSlot(slotData.slotIndex, itemData, slotData.amount);
                }
            }
        }

        if (TimeManager.Instance != null)
        {
            TimeManager.Instance.currentHour = saveData.gameTimeData.currentHour;
            TimeManager.Instance.currentDay = saveData.gameTimeData.currentDay;
            TimeManager.Instance.currentSeason = saveData.gameTimeData.currentSeason;
        }

        if(SoilManager.Instance != null)
        {
            SoilManager.Instance.currentFarmData = saveData.farmData;
            SoilManager.Instance.ReBuildFarm();
            SoilManager.Instance.ReBuildTree();
            SoilManager.Instance.ReBuildRock();
        }

        if (RanchManager.Instance != null) RanchManager.Instance.RestoreData(saveData.ranchData);
    }

    [ContextMenu("Open json")]
    public void OpenJson()
    {
        if (File.Exists(savepath))
        {
            Application.OpenURL(savepath);
        }
    }
}
