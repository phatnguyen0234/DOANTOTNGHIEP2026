using System;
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

        GameObject player = PlayerMovement.instance != null
            ? PlayerMovement.instance.gameObject
            : GameObject.FindWithTag("Player");

        PlayerStamina stamina = player != null ? player.GetComponent<PlayerStamina>() : PlayerStamina.Instance;
        if (stamina == null) stamina = PlayerStamina.Instance;

        if (PlayerMovement.instance != null && stamina != null)
        {
            saveData.playerData = new PlayerData(
                PlayerMovement.instance.transform.position,
                PlayerMovement.instance.lastDirection,
                stamina.CurrentStamina,
                stamina.Max);
        }

        CharacterStats stats = player != null ? player.GetComponent<CharacterStats>() : CharacterStats.Instance;
        if (stats == null) stats = CharacterStats.Instance;
        PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : PlayerHealth.Instance;
        if (health == null) health = PlayerHealth.Instance;
        EquipmentSystem equipment = player != null ? player.GetComponent<EquipmentSystem>() : EquipmentSystem.Instance;
        if (equipment == null) equipment = EquipmentSystem.Instance;
        SkillProgressionSystem skills = player != null ? player.GetComponent<SkillProgressionSystem>() : SkillProgressionSystem.Instance;
        if (skills == null) skills = SkillProgressionSystem.Instance;

        // Lưu hợp đồng chỉ số nhân vật (chỉ lưu dữ liệu gốc/trạng thái, không lưu Final Stats)
        saveData.characterStatsData = CharacterStatsSaveHandler.CaptureData(
            stats,
            health,
            stamina,
            equipment,
            skills);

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

        // Tiến độ hầm mỏ (tầng sâu nhất, mốc thang máy) sống trong dịch vụ tĩnh nên luôn capture được
        saveData.mineProgressData = MineProgressService.CaptureData();

        string json = JsonUtility.ToJson(saveData, true);
        File.WriteAllText(savepath, json);
    }

    public void LoadGame()
    {
        if (!File.Exists(savepath))
        {
            // Nếu chưa có file save nhưng vừa rời hầm mỏ về, vẫn tiêu thụ cờ preserve cho sạch sẽ
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        try
        {
            string json = File.ReadAllText(savepath);
            if (string.IsNullOrWhiteSpace(json))
            {
                MineTransitionContext.ConsumePreserveMineSessionOnLoad();
                return;
            }
            saveData = JsonUtility.FromJson<SaveData>(json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveManager] Không thể đọc file save '{savepath}': {ex.Message}");
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        if (saveData == null)
        {
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        // Khi vừa rời Mine.unity quay về Main.unity, giữ nguyên trạng thái Player runtime (Inventory, Equipment, Stats, HP, Stamina)
        // Chỉ tiêu thụ cờ PendingPreserveMineSessionOnLoad để MineEntrance.Start() vẫn nhận được cờ đặt vị trí trước cửa hầm.
        bool preserveMineSession = MineTransitionContext.ConsumePreserveMineSessionOnLoad();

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

            if (Inventory.Instance != null && saveData.inventoryData != null && saveData.inventoryData.slots != null)
            {
                Inventory.Instance.ClearAll();
                foreach (InventorySlotData slotData in saveData.inventoryData.slots)
                {
                    if (slotData == null || string.IsNullOrEmpty(slotData.itemId)) continue;
                    ItemData itemData = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(slotData.itemId) : null;
                    if (itemData != null)
                    {
                        Inventory.Instance.AddItemToSlot(slotData.slotIndex, itemData, slotData.amount);
                    }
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

        // Gộp theo Max nên an toàn cả khi vừa rời hầm mỏ (preserveMineSession) và save cũ thiếu khối này
        MineProgressService.RestoreData(saveData.mineProgressData);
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
