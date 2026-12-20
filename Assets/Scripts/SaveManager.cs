using System;
using System.IO;
using UnityEngine;
using System.Collections.Generic;
using Unity.U2D.Physics;

// Quản lý ghi/đọc file save.json.
// SaveManager chỉ đặt trong Main.unity (không DontDestroyOnLoad). Để vẫn lưu được khi thoát game ở scene khác
// (Mine, indoor...), bản SaveData gần nhất được giữ ở biến tĩnh và việc lưu khi thoát đi qua Application.quitting.
public class SaveManager : MonoBehaviour
{
    public static SaveManager Instance { get; private set; }
    private static string SavePath => Path.Combine(Application.persistentDataPath, "save.json");
    public SaveData saveData;
    public List<ItemData> itemDatabase = new List<ItemData>();

    // Bản SaveData gần nhất (sau lần Save/Load cuối) - sống qua các lần đổi scene
    private static SaveData lastKnownSaveData;

    // Reset trạng thái tĩnh khi vào Play Mode (hỗ trợ tắt Domain Reload) và đăng ký lưu khi thoát game
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        lastKnownSaveData = null;
        Application.quitting -= HandleApplicationQuitting;
        Application.quitting += HandleApplicationQuitting;
    }

    void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        LoadGame();
    }

    // Lưu khi thoát game ở bất kỳ scene nào
    private static void HandleApplicationQuitting()
    {
        if (Instance != null)
        {
            Instance.SaveGame();
            return;
        }

        SaveFromNonMainScene();
    }

    // Lưu khi đang ở scene không có SaveManager (Mine, indoor...).
    // Chỉ cập nhật dữ liệu sống cùng Player (Inventory, Stats, Stamina, tiến độ mỏ); giữ nguyên vị trí Player
    // và dữ liệu nông trại/chăn nuôi/thời gian của lần lưu trước, vì các manager đó chỉ tồn tại trong Main.
    public static void SaveFromNonMainScene()
    {
        if (lastKnownSaveData == null)
        {
            Debug.LogWarning("[SaveManager] Không có dữ liệu save gần nhất, bỏ qua lưu khi đang ở ngoài Main.");
            return;
        }

        CaptureAndWrite(lastKnownSaveData, captureWorldPosition: false);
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

        CaptureAndWrite(saveData, captureWorldPosition: true);
    }

    // Thu thập trạng thái runtime hiện có vào data rồi ghi ra file.
    // Manager nào không tồn tại trong scene hiện tại thì giữ nguyên khối dữ liệu cũ của nó.
    private static void CaptureAndWrite(SaveData saveData, bool captureWorldPosition)
    {
        GameObject player = PlayerMovement.instance != null
            ? PlayerMovement.instance.gameObject
            : GameObject.FindWithTag("Player");

        PlayerStamina stamina = player != null ? player.GetComponent<PlayerStamina>() : PlayerStamina.Instance;
        if (stamina == null) stamina = PlayerStamina.Instance;
        int money = 0;
        if(PlayerMoney.Instance != null)
        {
            money = PlayerMoney.Instance.CurrentMoney;
        }
        else if(saveData.playerData != null)
        {
            money = saveData.playerData.playerMoney;
        }
        if (PlayerMovement.instance != null && stamina != null)
        {
            // Ở ngoài Main, tọa độ hiện tại không thuộc bản đồ Main -> giữ vị trí/hướng của lần lưu trước
            bool keepOldPosition = !captureWorldPosition && saveData.playerData != null;
            // [MP-HOOK] BF-13: inside a co-op area (shifted far from the farm) save the farm position the player returns to.
            Vector3 position = keepOldPosition ? saveData.playerData.position : LocalAreaTransition.ResolveFarmPosition(PlayerMovement.instance.transform.position);
            Vector2 direction = keepOldPosition ? saveData.playerData.lastDirection : PlayerMovement.instance.lastDirection;

            saveData.playerData = new PlayerData(
                position,
                direction,
                stamina.CurrentStamina,
                stamina.Max, 
                money
                );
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

        if (Inventory.Instance != null)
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
        
        if (PlayerRecipeManager.Instance != null)
        {
            saveData.recipeProgressData = PlayerRecipeManager.Instance.CaptureProgress();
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

        if (ActManager.instance != null)
        {
            saveData.currentData = ActManager.instance.currentData;
        }

        // Tiến độ hầm mỏ (tầng sâu nhất, mốc thang máy) sống trong dịch vụ tĩnh nên luôn capture được
        saveData.mineProgressData = MineProgressService.CaptureData();

        // Rương: ChestStorage giữ dữ liệu mọi rương kể cả khi đang ở scene khác nên luôn capture được
        saveData.chestData = ChestStorage.CaptureAll();
        saveData.shippingLedgerEntries = ShippingLedger.Capture();

        string json = JsonUtility.ToJson(saveData, true);
        File.WriteAllText(SavePath, json);
        lastKnownSaveData = saveData;
    }

    public void LoadGame()
    {
        if (!File.Exists(SavePath))
        {
            // Nếu chưa có file save nhưng vừa rời hầm mỏ về, vẫn tiêu thụ cờ preserve cho sạch sẽ
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        try
        {
            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                MineTransitionContext.ConsumePreserveMineSessionOnLoad();
                return;
            }
            saveData = JsonUtility.FromJson<SaveData>(json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[SaveManager] Không thể đọc file save '{SavePath}': {ex.Message}");
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        if (saveData == null)
        {
            MineTransitionContext.ConsumePreserveMineSessionOnLoad();
            return;
        }

        lastKnownSaveData = saveData;

        // Rương là đối tượng của scene (không đi theo Player) nên nạp cả khi vừa rời hầm mỏ.
        // Chỉ có tác dụng ở lần Load đầu tiên của phiên; Chest.Start() (order 50) sẽ tự lấy dữ liệu ra.
        ChestStorage.LoadFromSave(saveData.chestData);
        ShippingLedger.Load(saveData.shippingLedgerEntries);
        // Khi vừa rời Mine.unity quay về Main.unity, giữ nguyên trạng thái Player runtime (Inventory, Equipment, Stats, HP, Stamina)
        // Chỉ tiêu thụ cờ PendingPreserveMineSessionOnLoad để MineEntrance.Start() vẫn nhận được cờ đặt vị trí trước cửa hầm.
        bool preserveMineSession = MineTransitionContext.ConsumePreserveMineSessionOnLoad();
        if (PlayerRecipeManager.Instance != null)
            PlayerRecipeManager.Instance.RestoreProgress(saveData.recipeProgressData, saveData.inventoryData);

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
            if(PlayerMoney.Instance != null && saveData.playerData != null)
            {
                PlayerMoney.Instance.LoadMoney(saveData.playerData.playerMoney);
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
                        Inventory.Instance.GetSlot(slotData.slotIndex)?.SetItem(itemData, slotData.amount);
                    }
                }
                Inventory.Instance.NotifyInventoryChanged();
            }
        }

        if (TimeManager.Instance != null && saveData.gameTimeData != null)
        {
            TimeManager.Instance.currentHour = saveData.gameTimeData.currentHour;
            TimeManager.Instance.currentDay = saveData.gameTimeData.currentDay;
            TimeManager.Instance.currentSeason = saveData.gameTimeData.currentSeason;
        }

        // [MP-HOOK] The host supplies farm state to connected peers.
        var network = Unity.Netcode.NetworkManager.Singleton;
        if (SoilManager.Instance != null && saveData.farmData != null &&
            (network == null || !network.IsListening || network.IsServer))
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

        if(ActManager.instance != null && saveData.currentData != null)
        {
            ActManager.instance.LoadData(saveData.currentData);
        }   
        // Gộp theo Max nên an toàn cả khi vừa rời hầm mỏ (preserveMineSession) và save cũ thiếu khối này
        MineProgressService.RestoreData(saveData.mineProgressData);
    }

    [ContextMenu("Open json")]
    public void OpenJson()
    {
        if (File.Exists(SavePath))
        {
            Application.OpenURL(SavePath);
        }
    }
}
