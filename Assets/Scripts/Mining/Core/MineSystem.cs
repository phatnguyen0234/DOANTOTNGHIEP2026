using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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
    public event Action<string> OnPlayerKnockedOut;
    public event Action OnMineExited;

    private bool isTransitioning = false;
    private bool isKnockoutInProgress = false;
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
            SubscribeCurrentFloorRocks(generated.SpawnedRocks);
            SubscribeCurrentFloorEnemies(generated.SpawnedEnemies);

            if (player != null)
            {
                // [MP-HOOK] Publish local mine presence only after the floor has loaded.
                if (LocalAreaTransition.IsLocalAreaObject(gameObject))
                    LocalAreaTransition.EnterMineFloor(floorNumber, generated.EntryWorldPosition);
                else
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
                exitController.InitializeFloor(floorData, generated, hasNextFloor);
            }

            // Ghi nhận tiến độ lâu dài: mốc thang máy mở khi tầng là checkpoint hoặc nằm trong danh sách mốc của database
            bool isElevatorCheckpoint = floorData.IsElevatorCheckpoint || IsElevatorMilestone(floorNumber);
            MineProgressService.RegisterFloorReached(floorNumber, isElevatorCheckpoint);

            OnFloorLoaded?.Invoke(floorNumber, floorData);

            Debug.Log($"[MineSystem] Đã khởi tạo Tầng {floorNumber} (Map: {Session.selectedMapId}, Rocks: {Session.initialRockCount}, Enemies: {generated.SpawnedEnemies.Count}, Fallback: {generated.UsedFallback}).");
            return true;
        }
        finally
        {
            // Đang trong chuỗi chuyển tầng (fade) hoặc ngất xỉu: để coroutine đó mở khóa khi màn hình đã sáng lại,
            // nếu không người chơi đi lại được trong lúc màn hình vẫn đen.
            if (player != null)
            {
                player.SetMovementLocked(false);
            }
        }
    }

    // Kiểm tra tầng có nằm trong danh sách mốc thang máy của MineFloorDatabase không.
    private bool IsElevatorMilestone(int floorNumber)
    {
        if (floorDatabase == null || floorDatabase.ElevatorMilestones == null) return false;

        IReadOnlyList<int> milestones = floorDatabase.ElevatorMilestones;
        for (int i = 0; i < milestones.Count; i++)
        {
            if (milestones[i] == floorNumber) return true;
        }
        return false;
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
                    message: string.Empty,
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
        // [MP-HOOK] BF-11: check before clearing the floor so a blocked exit keeps the player on a playable map.
        if (!NetworkSceneTransition.CanLoadScene(out string blockedReason))
        {
            Debug.LogWarning($"[MineSystem] Cannot leave the mine: {blockedReason}");
            if (MineToastUI.Instance != null) MineToastUI.Instance.ShowToast("Chưa thể rời hầm mỏ lúc này", MineToastType.Warn);
            return;
        }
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

        // [MP-HOOK] BF-11 / BF-13: networked sessions must not use SceneManager.LoadScene (the avatar would be destroyed).
        bool leavesLocalArea = LocalAreaTransition.IsInArea;
        NetworkSceneTransition.LoadScene(returnScene);
        if (leavesLocalArea)
        {
            // Co-op does not reload Main.unity, so MineEntrance.Start / SaveManager.LoadGame never consume these flags,
            // and PlayerMovement.OnSceneLoaded never clears the exit / knockout movement locks.
            MineTransitionContext.ClearReturnFlags();
            if (player != null)
            {
                player.SetFacingDirection(Vector2.down);
                player.ResetMovementLocks();
            }
        }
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

        if (exitController != null)
        {
            exitController.NotifyRockBroken(brokenRock);
        }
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

    // Chỉ gỡ quái đã chết khỏi danh sách theo dõi (dùng cho FreezeAllEnemies); quái không còn ảnh hưởng tới lối xuống.
    private void HandleEnemyDied(MineEnemy deadEnemy, Vector3 deathPos)
    {
        if (deadEnemy != null)
        {
            deadEnemy.OnDied -= HandleEnemyDied;
            trackedFloorEnemies.Remove(deadEnemy);
        }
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

    private void ClearLeftoverWorldItems()
    {
        WorldItem[] leftovers = FindObjectsByType<WorldItem>(FindObjectsInactive.Include);
        for (int i = 0; i < leftovers.Length; i++)
        {
            // [MP-HOOK] BF-13: in co-op Main.unity stays loaded; only clear drops of the mine scene, never farm drops.
            if (leftovers[i] != null && leftovers[i].gameObject.scene == gameObject.scene)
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
