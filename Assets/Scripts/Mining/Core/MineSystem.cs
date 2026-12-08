using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Snapshot trạng thái tầng hiện tại gửi tới MineHUD để tránh coupling trực tiếp.
public struct MineFloorStatus
{
    public int FloorNumber;
    public int MaxFloorNumber;
    public string MapDisplayName;
    public MineFloorType FloorType;
    public int RemainingRocks;
    public int AliveEnemies;
    public bool ExitSpawned;
}

// Điều phối trung tâm mỏng trong Scene Mine.unity.
// Kết nối MineFloorDatabase, MineMapGenerator, MineExitController, CameraFollow (dùng chung từ Main) và PlayerMovement.
public class MineSystem : MonoBehaviour
{
    public static MineSystem Instance { get; private set; }

    [Header("Configuration")]
    [SerializeField] private MineFloorDatabase floorDatabase;

    [Header("Scene Dependencies")]
    [SerializeField] private MineMapGenerator mapGenerator;
    [SerializeField] private MineExitController exitController;
    [SerializeField] private CameraFollow cameraFollow;

    [Header("Floor Transition")]
    [SerializeField, Min(0.05f)] private float floorFadeDuration = 0.25f;
    [SerializeField, Min(0f)] private float floorHoldDuration = 0.25f;

    public MineSessionData Session { get; private set; }
    public MineFloorData CurrentFloorData { get; private set; }
    public MineGeneratedMapResult CurrentMapResult { get; private set; }
    public MineExitController ExitController => exitController;
    public MineFloorDatabase FloorDatabase => floorDatabase;
    public bool IsTransitioning => isTransitioning;
    public bool IsKnockoutInProgress => isKnockoutInProgress;

    public event Action<int, MineFloorData> OnFloorLoaded;
    public event Action<MineFloorStatus> OnFloorStatusChanged;
    public event Action<Rock> OnFloorRockBroken;
    public event Action<MineEnemy, Vector3> OnFloorEnemyDied;
    public event Action<string> OnPlayerKnockedOut;
    public event Action OnMineExited;

    private bool isTransitioning = false;
    private bool isKnockoutInProgress = false;
    private float clearEnemiesWatchdogTimer = 0f;
    private readonly List<Rock> trackedFloorRocks = new List<Rock>();
    private readonly List<MineEnemy> trackedFloorEnemies = new List<MineEnemy>();
    private ItemCollector subscribedCollector;
    private PlayerHealth subscribedPlayerHealth;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Session = new MineSessionData();
        MineTransitionContext.IsInMine = true;
    }

    private void Start()
    {
        ResolveDependencies();
        EnsurePlayerCharacterStats();
        EnsurePlayerEquipment();
        EnsurePlayerItemCollector();
        EnsurePlayerHealth();

        int startFloor = Mathf.Max(1, MineTransitionContext.PendingStartFloor);
        Session.Reset(startFloor);
        LoadFloor(startFloor);
    }

    private void Update()
    {
        if (isTransitioning || isKnockoutInProgress) return;
        if (CurrentFloorData == null || CurrentFloorData.ExitCondition != MineExitConditionType.ClearAllEnemies) return;
        if (exitController == null || exitController.ExitSpawned) return;

        clearEnemiesWatchdogTimer += Time.deltaTime;
        if (clearEnemiesWatchdogTimer < 0.5f) return;
        clearEnemiesWatchdogTimer = 0f;

        int actualAlive = CountAliveTrackedEnemies();
        if (actualAlive != Session.aliveEnemyCount)
        {
            Session.aliveEnemyCount = actualAlive;
            exitController.SyncAliveEnemyCount(actualAlive);
            EmitFloorStatusChanged();
        }
    }

    private void OnDestroy()
    {
        UnsubscribeCurrentFloorRocks();
        UnsubscribeCurrentFloorEnemies();
        UnsubscribeItemCollector();
        UnsubscribePlayerHealth();

        if (exitController != null)
        {
            exitController.CleanupFloor();
        }

        if (Instance == this)
        {
            Instance = null;
        }

        MineTransitionContext.IsInMine = false;
    }

    public void ConfigureDependencies(MineFloorDatabase database, MineMapGenerator generator, CameraFollow camFollow)
    {
        floorDatabase = database;
        mapGenerator = generator;
        cameraFollow = camFollow;
    }

    public bool LoadFloor(int floorNumber)
    {
        ResolveDependencies();

        if (floorDatabase == null)
        {
            Debug.LogError("[MineSystem] Chưa gán MineFloorDatabase!");
            return false;
        }

        if (mapGenerator == null)
        {
            Debug.LogError("[MineSystem] Chưa gán MineMapGenerator!");
            return false;
        }

        MineFloorData floorData = floorDatabase.GetFloorData(floorNumber);
        if (floorData == null)
        {
            Debug.LogError($"[MineSystem] Không tìm thấy cấu hình cho tầng {floorNumber} trong MineFloorDatabase!");
            return false;
        }

        PlayerMovement player = PlayerMovement.instance;
        if (player != null)
        {
            player.SetMovementLocked(true);
        }

        try
        {
            UnsubscribeCurrentFloorRocks();
            UnsubscribeCurrentFloorEnemies();
            if (exitController != null)
            {
                exitController.CleanupFloor();
            }
            ClearLeftoverWorldItems();

            MineGeneratedMapResult generated = mapGenerator.GenerateFloor(floorData);
            if (!generated.Success || generated.MapInstance == null)
            {
                Debug.LogError($"[MineSystem] Khởi tạo bản đồ tầng {floorNumber} thất bại!");
                return false;
            }

            CurrentFloorData = floorData;
            CurrentMapResult = generated;

            Session.currentFloor = floorNumber;
            Session.selectedMapId = floorData.MapData != null ? floorData.MapData.MapId : string.Empty;
            Session.ResetFloorState();
            Session.initialRockCount = generated.SpawnedRocks.Count;
            Session.remainingRockCount = generated.SpawnedRocks.Count;
            Session.aliveEnemyCount = generated.SpawnedEnemies.Count;
            SubscribeCurrentFloorRocks(generated.SpawnedRocks);
            SubscribeCurrentFloorEnemies(generated.SpawnedEnemies);

            if (player != null)
            {
                player.transform.position = generated.EntryWorldPosition;
                player.SetFacingDirection(Vector2.down);
            }

            if (cameraFollow != null)
            {
                if (cameraFollow.clampMin != null && generated.MapInstance.CameraClampMin != null)
                {
                    cameraFollow.clampMin.position = generated.MapInstance.CameraClampMin.position;
                }

                if (cameraFollow.clampMax != null && generated.MapInstance.CameraClampMax != null)
                {
                    cameraFollow.clampMax.position = generated.MapInstance.CameraClampMax.position;
                }

                Vector3 camPos = cameraFollow.transform.position;
                cameraFollow.transform.position = new Vector3(generated.EntryWorldPosition.x, generated.EntryWorldPosition.y, camPos.z);
            }

            bool hasNextFloor = floorDatabase.HasFloor(floorNumber + 1);
            if (exitController != null)
            {
                exitController.InitializeFloor(floorData, generated, hasNextFloor, initialEnemyCount: generated.SpawnedEnemies.Count);
            }

            OnFloorLoaded?.Invoke(floorNumber, floorData);
            EmitFloorStatusChanged();

            if (floorData.FloorType == MineFloorType.ClearEnemies && generated.SpawnedEnemies.Count > 0 && MineToastUI.Instance != null)
            {
                MineToastUI.Instance.ShowToast(
                    $"Phòng Quái Vật! Tiêu diệt toàn bộ {generated.SpawnedEnemies.Count} quái để mở lối xuống!",
                    MineToastType.Warn);
            }

            Debug.Log($"[MineSystem] Đã khởi tạo Tầng {floorNumber} (Map: {Session.selectedMapId}, Rocks: {Session.initialRockCount}, Enemies: {Session.aliveEnemyCount}, Fallback: {generated.UsedFallback}).");
            return true;
        }
        finally
        {
            if (player != null)
            {
                player.SetMovementLocked(false);
            }
        }
    }

    public bool CanTransitionToNextFloor()
    {
        if (isTransitioning || isKnockoutInProgress || floorDatabase == null || Session == null) return false;
        return floorDatabase.HasFloor(Session.currentFloor + 1);
    }

    public bool RequestNextFloor()
    {
        if (!CanTransitionToNextFloor()) return false;

        int nextFloor = Session.currentFloor + 1;
        StartCoroutine(TransitionToFloorRoutine(nextFloor));
        return true;
    }

    private IEnumerator TransitionToFloorRoutine(int targetFloor)
    {
        isTransitioning = true;

        PlayerMovement player = PlayerMovement.instance;
        PlayerHealth playerHealth = PlayerHealth.Instance;
        if (player != null)
        {
            player.SetMovementLocked(true);
        }
        if (playerHealth != null)
        {
            playerHealth.SetExternalInvulnerable(true);
        }
        FreezeAllEnemies(true);

        try
        {
            if (ScreenFader.Instance != null)
            {
                bool fadeFinished = false;
                ScreenFader.Instance.FadeTransition(
                    midAction: () => LoadFloor(targetFloor),
                    message: $"Tầng {targetFloor}",
                    customFadeDuration: floorFadeDuration,
                    holdDuration: floorHoldDuration,
                    onComplete: () => fadeFinished = true
                );

                while (!fadeFinished)
                {
                    yield return null;
                }
            }
            else
            {
                LoadFloor(targetFloor);
                yield return null;
            }
        }
        finally
        {
            if (playerHealth != null)
            {
                playerHealth.SetExternalInvulnerable(false);
            }
            if (player != null)
            {
                player.SetMovementLocked(false);
            }
            isTransitioning = false;
        }
    }

    public void ExitMineToFarm()
    {
        if (isTransitioning) return;
        isTransitioning = true;

        PlayerMovement player = PlayerMovement.instance;
        if (player != null)
        {
            player.SetMovementLocked(true);
        }

        MineTransitionContext.MarkReturningFromMine();

        OnMineExited?.Invoke();

        UnsubscribeCurrentFloorRocks();
        UnsubscribeCurrentFloorEnemies();
        if (exitController != null)
        {
            exitController.CleanupFloor();
        }
        ClearLeftoverWorldItems();

        if (mapGenerator != null)
        {
            mapGenerator.ClearCurrentMap();
        }

        string returnScene = string.IsNullOrEmpty(MineTransitionContext.ReturnSceneName)
            ? "Main"
            : MineTransitionContext.ReturnSceneName;

        SceneManager.LoadScene(returnScene);
    }

    private void SubscribeCurrentFloorRocks(List<Rock> rocks)
    {
        UnsubscribeCurrentFloorRocks();
        if (rocks == null) return;

        for (int i = 0; i < rocks.Count; i++)
        {
            Rock rock = rocks[i];
            if (rock == null) continue;
            rock.OnRockBroken += HandleRockBroken;
            trackedFloorRocks.Add(rock);
        }
    }

    private void UnsubscribeCurrentFloorRocks()
    {
        for (int i = 0; i < trackedFloorRocks.Count; i++)
        {
            if (trackedFloorRocks[i] != null)
            {
                trackedFloorRocks[i].OnRockBroken -= HandleRockBroken;
            }
        }
        trackedFloorRocks.Clear();
    }

    private void HandleRockBroken(Rock brokenRock)
    {
        if (brokenRock != null)
        {
            brokenRock.OnRockBroken -= HandleRockBroken;
            trackedFloorRocks.Remove(brokenRock);
        }

        Session.rocksBrokenCount++;
        Session.remainingRockCount = Mathf.Max(0, Session.remainingRockCount - 1);

        if (exitController != null)
        {
            exitController.NotifyRockBroken(brokenRock);
        }

        OnFloorRockBroken?.Invoke(brokenRock);
        EmitFloorStatusChanged();
    }

    private void SubscribeCurrentFloorEnemies(List<MineEnemy> enemies)
    {
        UnsubscribeCurrentFloorEnemies();
        if (enemies == null) return;

        for (int i = 0; i < enemies.Count; i++)
        {
            MineEnemy enemy = enemies[i];
            if (enemy == null || enemy.IsDead) continue;
            enemy.OnDied += HandleEnemyDied;
            trackedFloorEnemies.Add(enemy);
        }
    }

    private void UnsubscribeCurrentFloorEnemies()
    {
        for (int i = 0; i < trackedFloorEnemies.Count; i++)
        {
            if (trackedFloorEnemies[i] != null)
            {
                trackedFloorEnemies[i].OnDied -= HandleEnemyDied;
            }
        }
        trackedFloorEnemies.Clear();
    }

    private void FreezeAllEnemies(bool frozen)
    {
        for (int i = 0; i < trackedFloorEnemies.Count; i++)
        {
            if (trackedFloorEnemies[i] != null && !trackedFloorEnemies[i].IsDead)
            {
                trackedFloorEnemies[i].SetFrozen(frozen);
            }
        }
    }

    private void HandleEnemyDied(MineEnemy deadEnemy, Vector3 deathPos)
    {
        if (deadEnemy != null)
        {
            deadEnemy.OnDied -= HandleEnemyDied;
            trackedFloorEnemies.Remove(deadEnemy);
        }

        int actualAlive = CountAliveTrackedEnemies();
        Session.aliveEnemyCount = actualAlive;

        if (exitController != null)
        {
            exitController.NotifyEnemyDied(deathPos);
            exitController.SyncAliveEnemyCount(actualAlive, deathPos);
        }

        OnFloorEnemyDied?.Invoke(deadEnemy, deathPos);
        EmitFloorStatusChanged();
    }

    private int CountAliveTrackedEnemies()
    {
        int alive = 0;
        for (int i = trackedFloorEnemies.Count - 1; i >= 0; i--)
        {
            MineEnemy enemy = trackedFloorEnemies[i];
            if (enemy == null || enemy.IsDead)
            {
                trackedFloorEnemies.RemoveAt(i);
                continue;
            }
            alive++;
        }
        return alive;
    }

    private void EnsurePlayerCharacterStats()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        CharacterStats stats = player.GetComponent<CharacterStats>();
        if (stats == null)
        {
            stats = player.gameObject.AddComponent<CharacterStats>();
        }
        stats.EnsureInitialized();
    }

    private void EnsurePlayerEquipment()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        CharacterStats stats = player.GetComponent<CharacterStats>();
        EquipmentSystem equipment = player.GetComponent<EquipmentSystem>();
        if (equipment == null)
        {
            equipment = player.gameObject.AddComponent<EquipmentSystem>();
        }

        EquipmentStatProvider provider = player.GetComponent<EquipmentStatProvider>();
        if (provider == null)
        {
            provider = player.gameObject.AddComponent<EquipmentStatProvider>();
        }

        if (stats != null)
        {
            provider.Bind(stats, equipment);
        }
    }

    private void EnsurePlayerHealth()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        CharacterStats stats = player.GetComponent<CharacterStats>();
        PlayerHealth health = player.GetComponent<PlayerHealth>();
        bool addedNow = false;
        if (health == null)
        {
            health = player.gameObject.AddComponent<PlayerHealth>();
            addedNow = true;
        }
        if (stats != null)
        {
            health.BindCharacterStats(stats);
        }

        UnsubscribePlayerHealth();
        subscribedPlayerHealth = health;
        subscribedPlayerHealth.OnKnockedOut += HandlePlayerKnockedOut;

        // Chỉ reset đầy máu nếu mới gắn PlayerHealth hoặc Player đang Knockout/HP <= 0;
        // giữ nguyên HP và chỉ số hiện có khi đi vào hầm mỏ (STAT-12).
        if (addedNow || subscribedPlayerHealth.IsKnockedOut || subscribedPlayerHealth.CurrentHp <= 0)
        {
            subscribedPlayerHealth.ResetFullHealth();
        }
        else
        {
            subscribedPlayerHealth.NotifyCurrentHealth();
        }
    }

    private void UnsubscribePlayerHealth()
    {
        if (subscribedPlayerHealth != null)
        {
            subscribedPlayerHealth.OnKnockedOut -= HandlePlayerKnockedOut;
            subscribedPlayerHealth = null;
        }
    }

    private void HandlePlayerKnockedOut(string reason)
    {
        if (isKnockoutInProgress || isTransitioning) return;
        isKnockoutInProgress = true;

        FreezeAllEnemies(true);

        PlayerMovement player = PlayerMovement.instance;
        if (player != null)
        {
            player.SetMovementLocked(true);
        }

        OnPlayerKnockedOut?.Invoke(reason);

        int currentFloor = Session != null ? Session.currentFloor : 1;

        if (BlitzyUI.UIManager.Instance != null &&
            Resources.Load<GameObject>($"Prefabs/UI/Screens/{BlitzyUI.ScreenIds.MineKnockout.defaultPrefabName}") != null)
        {
            // Đóng mọi màn hình phụ đang mở (ví dụ InventoryScreen) để MineKnockoutScreen luôn sạch trên cùng
            int guard = 0;
            while (BlitzyUI.UIManager.Instance.HasActiveScreens && guard < 8)
            {
                BlitzyUI.Screen top = BlitzyUI.UIManager.Instance.GetTopScreen();
                if (top == null || top.id == BlitzyUI.ScreenIds.MineKnockout) break;

                int countBefore = BlitzyUI.UIManager.Instance.ActiveScreenCount;
                BlitzyUI.UIManager.Instance.QueuePop();
                guard++;

                // Nếu màn hình đóng bất đồng bộ, dừng vòng lặp tránh xếp hàng Pop trùng lặp
                if (BlitzyUI.UIManager.Instance.ActiveScreenCount >= countBefore) break;
            }

            BlitzyUI.Screen.Data data = new BlitzyUI.Screen.Data();
            data.Add("reason", reason);
            data.Add("floor", currentFloor);
            data.Add("onConfirm", (Action)CompleteKnockoutReturnToFarm);

            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.MineKnockout, data);
            return;
        }

        StartCoroutine(KnockoutFallbackRoutine(reason));
    }

    private IEnumerator KnockoutFallbackRoutine(string reason)
    {
        if (MineToastUI.Instance != null)
        {
            MineToastUI.Instance.ShowToast(reason, MineToastType.Warn);
        }
        yield return new WaitForSecondsRealtime(1.2f);
        CompleteKnockoutReturnToFarm();
    }

    private void CompleteKnockoutReturnToFarm()
    {
        if (subscribedPlayerHealth != null)
        {
            subscribedPlayerHealth.ResetFullHealth();
        }
        else if (PlayerHealth.Instance != null)
        {
            PlayerHealth.Instance.ResetFullHealth();
        }

        isKnockoutInProgress = false;
        ExitMineToFarm();
    }

    public MineFloorStatus BuildCurrentFloorStatus()
    {
        return new MineFloorStatus
        {
            FloorNumber = Session != null ? Session.currentFloor : 1,
            MaxFloorNumber = floorDatabase != null ? Mathf.Max(1, floorDatabase.MaxFloorNumber) : 10,
            MapDisplayName = CurrentFloorData != null && CurrentFloorData.MapData != null
                ? CurrentFloorData.MapData.DisplayName
                : string.Empty,
            FloorType = CurrentFloorData != null ? CurrentFloorData.FloorType : MineFloorType.Normal,
            RemainingRocks = Session != null ? Session.remainingRockCount : 0,
            AliveEnemies = exitController != null ? exitController.AliveEnemyCount : (Session != null ? Session.aliveEnemyCount : 0),
            ExitSpawned = exitController != null ? exitController.ExitSpawned : (Session != null && Session.exitSpawned)
        };
    }

    public void EmitFloorStatusChanged()
    {
        OnFloorStatusChanged?.Invoke(BuildCurrentFloorStatus());
    }

    private void EnsurePlayerItemCollector()
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        ItemCollector collector = player.GetComponent<ItemCollector>();
        if (collector == null)
        {
            collector = player.gameObject.AddComponent<ItemCollector>();
        }

        UnsubscribeItemCollector();
        subscribedCollector = collector;
        subscribedCollector.OnInventoryFull += HandleInventoryFull;
    }

    private void UnsubscribeItemCollector()
    {
        if (subscribedCollector != null)
        {
            subscribedCollector.OnInventoryFull -= HandleInventoryFull;
            subscribedCollector = null;
        }
    }

    private void HandleInventoryFull(ItemData item, int remainingAmount)
    {
        if (MineToastUI.Instance != null)
        {
            MineToastUI.Instance.ShowToast("Túi đồ đã đầy!", MineToastType.Warn);
            return;
        }

        Vector3 pos = PlayerMovement.instance != null
            ? PlayerMovement.instance.transform.position
            : transform.position;

        RanchFeedback.Text(pos, "Túi đồ đã đầy!", RanchFeedback.Warn);
    }

    private static void ClearLeftoverWorldItems()
    {
        WorldItem[] leftovers = FindObjectsByType<WorldItem>(FindObjectsInactive.Include);
        for (int i = 0; i < leftovers.Length; i++)
        {
            if (leftovers[i] != null)
            {
                Destroy(leftovers[i].gameObject);
            }
        }
    }

    private void ResolveDependencies()
    {
        if (mapGenerator == null)
        {
            mapGenerator = GetComponent<MineMapGenerator>();
            if (mapGenerator == null) mapGenerator = FindAnyObjectByType<MineMapGenerator>();
        }

        if (exitController == null)
        {
            exitController = GetComponent<MineExitController>();
            if (exitController == null) exitController = FindAnyObjectByType<MineExitController>();
        }

        if (cameraFollow == null && Camera.main != null)
        {
            cameraFollow = Camera.main.GetComponent<CameraFollow>();
        }

        if (cameraFollow == null)
        {
            cameraFollow = FindAnyObjectByType<CameraFollow>();
        }
    }
}
