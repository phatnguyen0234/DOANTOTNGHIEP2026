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
        if (saveData == null)
        {
            saveData = new SaveData();
        }

        if (PlayerMovement.instance != null && PlayerStamina.Instance != null)
        {
            saveData.playerData = new PlayerData(
                PlayerMovement.instance.transform.position,
                PlayerMovement.instance.lastDirection,
                PlayerStamina.Instance.CurrentStamina,
                PlayerStamina.Instance.Max);
        }

        // Lưu hợp đồng chỉ số nhân vật (chỉ lưu dữ liệu gốc/trạng thái, không lưu Final Stats)
        saveData.characterStatsData = CharacterStatsSaveHandler.CaptureData(
            CharacterStats.Instance,
            PlayerHealth.Instance,
            PlayerStamina.Instance,
            EquipmentSystem.Instance,
            SkillProgressionSystem.Instance);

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

        // Khi vừa rời Mine.unity quay về Main.unity, giữ nguyên trạng thái Player runtime (Inventory, Equipment, Stats, HP, Stamina)
        bool preserveMineSession = MineTransitionContext.IsReturningFromMine;

        GameObject player = PlayerMovement.instance != null
            ? PlayerMovement.instance.gameObject
            : GameObject.FindWithTag("Player");

        if (!preserveMineSession)
        {
            if (player != null && saveData.playerData != null)
            {
                player.transform.position = saveData.playerData.position;
            }
            if (PlayerMovement.instance != null && saveData.playerData != null)
            {
                PlayerMovement.instance.lastDirection = saveData.playerData.lastDirection;
            }

            CharacterStats stats = player != null ? player.GetComponent<CharacterStats>() : CharacterStats.Instance;
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : PlayerHealth.Instance;
            PlayerStamina stamina = player != null ? player.GetComponent<PlayerStamina>() : PlayerStamina.Instance;
            EquipmentSystem equipment = player != null ? player.GetComponent<EquipmentSystem>() : EquipmentSystem.Instance;
            EquipmentStatProvider equipmentProvider = player != null ? player.GetComponent<EquipmentStatProvider>() : null;
            SkillProgressionSystem skills = player != null ? player.GetComponent<SkillProgressionSystem>() : SkillProgressionSystem.Instance;
            SkillStatProvider skillProvider = player != null ? player.GetComponent<SkillStatProvider>() : null;

            if (stats != null || equipment != null || health != null)
            {
                CharacterStatsSaveHandler.RestoreData(
                    saveData.characterStatsData,
                    saveData.playerData,
                    stats,
                    health,
                    stamina,
                    equipment,
                    equipmentProvider,
                    skills,
                    skillProvider);
            }
            else if (stamina != null && saveData.playerData != null)
            {
                stamina.LoadStamina(saveData.playerData.currentStamina, saveData.playerData.maxStamina);
            }

            if (Inventory.Instance != null && saveData.inventoryData != null)
            {
                Inventory.Instance.ClearAll();
                foreach (InventorySlotData slotData in saveData.inventoryData.slots)
                {
                    ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(slotData.itemId) : null;
                    if (itemData != null)
                    {
                        Inventory.Instance.AddItemToSlot(slotData.slotIndex, itemData, slotData.amount);
                    }
                }
            }
        }
        else
        {
            MineTransitionContext.IsReturningFromMine = false;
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
