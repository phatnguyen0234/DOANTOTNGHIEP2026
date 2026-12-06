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

    public event Action<int, MineFloorData> OnFloorLoaded;
    public event Action<MineFloorStatus> OnFloorStatusChanged;
    public event Action<Rock> OnFloorRockBroken;
    public event Action OnMineExited;

    private bool isTransitioning = false;
    private readonly List<Rock> trackedFloorRocks = new List<Rock>();
    private ItemCollector subscribedCollector;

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
        EnsurePlayerItemCollector();

        int startFloor = Mathf.Max(1, MineTransitionContext.PendingStartFloor);
        Session.Reset(startFloor);
        LoadFloor(startFloor);
    }

    private void OnDestroy()
    {
        UnsubscribeCurrentFloorRocks();
        UnsubscribeItemCollector();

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
            SubscribeCurrentFloorRocks(generated.SpawnedRocks);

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
                exitController.InitializeFloor(floorData, generated, hasNextFloor, initialEnemyCount: 0);
            }

            OnFloorLoaded?.Invoke(floorNumber, floorData);
            EmitFloorStatusChanged();
            Debug.Log($"[MineSystem] Đã khởi tạo Tầng {floorNumber} (Map: {Session.selectedMapId}, Rocks: {Session.initialRockCount}, Fallback: {generated.UsedFallback}).");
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
        if (isTransitioning || floorDatabase == null || Session == null) return false;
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
        if (player != null)
        {
            player.SetMovementLocked(true);
        }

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

        MineTransitionContext.IsReturningFromMine = true;
        MineTransitionContext.IsInMine = false;

        OnMineExited?.Invoke();

        UnsubscribeCurrentFloorRocks();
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
