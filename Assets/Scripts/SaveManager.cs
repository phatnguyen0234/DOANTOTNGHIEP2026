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
        // [MP-HOOK] Skip saving if local player systems are not spawned yet or already despawned on disconnect/quit
        if (PlayerMovement.instance == null || PlayerStamina.Instance == null || Inventory.Instance == null)
        {
            return;
        }

        if (saveData == null)
        {
            saveData = new SaveData();
        }

        saveData.playerData = new PlayerData(
            PlayerMovement.instance.transform.position,
            PlayerMovement.instance.lastDirection,
            PlayerStamina.Instance.CurrentStamina,
            PlayerStamina.Instance.Max
        );

        if (Inventory.Instance != null)
        {
            List<InventorySlotData> slotDataList = new List<InventorySlotData>();
            for (int i = 0; i < Inventory.Instance.Slots.Count; i++)
            {
                InventorySlot slot = Inventory.Instance.GetSlot(i);
                if (!slot.IsEmpty())
                {
                    slotDataList.Add(new InventorySlotData(i, slot.ItemData.ItemID, slot.Amount));
                }
            }
            saveData.inventoryData = new InventoryData(Inventory.Instance.Capacity, slotDataList);
        }

        if (TimeManager.Instance != null)
        {
            saveData.gameTimeData = new GameTimeData(TimeManager.Instance.currentHour, TimeManager.Instance.currentDay, TimeManager.Instance.currentSeason);
        }

        if (SoilManager.Instance != null)
        {
            saveData.farmData = SoilManager.Instance.currentFarmData;
        }

        if (RanchManager.Instance != null)
        {
            saveData.ranchData = RanchManager.Instance.CaptureData();
        }

        string json = JsonUtility.ToJson(saveData, true);
        File.WriteAllText(savepath, json);
    }

    public void LoadGame()
    {
        if (!File.Exists(savepath))
        {
            return;
        }

        string json = File.ReadAllText(savepath);
        saveData = JsonUtility.FromJson<SaveData>(json);
        if (saveData == null) return;

        // [MP-HOOK] Prefer active spawned PlayerMovement.instance over tag lookup when applying saved position.
        GameObject player = PlayerMovement.instance != null
            ? PlayerMovement.instance.gameObject
            : GameObject.FindWithTag("Player");
        if (player != null && saveData.playerData != null)
        {
            player.transform.position = saveData.playerData.position;
        }

        if (PlayerMovement.instance != null && saveData.playerData != null)
        {
            PlayerMovement.instance.lastDirection = saveData.playerData.lastDirection;
        }

        if (PlayerStamina.Instance != null && saveData.playerData != null)
        {
            PlayerStamina.Instance.LoadStamina(saveData.playerData.currentStamina, saveData.playerData.maxStamina);
        }

        if (Inventory.Instance != null && saveData.inventoryData != null && saveData.inventoryData.slots != null && ItemDatabase.Instance != null)
        {
            Inventory.Instance.ClearAll();
            foreach (InventorySlotData slotData in saveData.inventoryData.slots)
            {
                ItemData itemData = ItemDatabase.Instance.GetItemById(slotData.itemId);
                if (itemData != null)
                {
                    Inventory.Instance.AddItemToSlot(slotData.slotIndex, itemData, slotData.amount);
                }
            }
        }

        if (TimeManager.Instance != null && saveData.gameTimeData != null)
        {
            TimeManager.Instance.currentHour = saveData.gameTimeData.currentHour;
            TimeManager.Instance.currentDay = saveData.gameTimeData.currentDay;
            TimeManager.Instance.currentSeason = saveData.gameTimeData.currentSeason;
        }

        if (SoilManager.Instance != null && saveData.farmData != null)
        {
            SoilManager.Instance.currentFarmData = saveData.farmData;
            SoilManager.Instance.ReBuildFarm();
            SoilManager.Instance.ReBuildTree();
            SoilManager.Instance.ReBuildRock();
        }

        if (RanchManager.Instance != null && saveData.ranchData != null)
        {
            RanchManager.Instance.RestoreData(saveData.ranchData);
        }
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