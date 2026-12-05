using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Điều phối trung tâm mỏng trong Scene Mine.unity.
// Kết nối MineFloorDatabase, MineMapGenerator, CameraFollow (dùng chung từ Main) và PlayerMovement.
public class MineSystem : MonoBehaviour
{
    public static MineSystem Instance { get; private set; }

    [Header("Configuration")]
    [SerializeField] private MineFloorDatabase floorDatabase;

    [Header("Scene Dependencies")]
    [SerializeField] private MineMapGenerator mapGenerator;
    [SerializeField] private CameraFollow cameraFollow;

    public MineSessionData Session { get; private set; }
    public MineFloorData CurrentFloorData { get; private set; }
    public MineGeneratedMapResult CurrentMapResult { get; private set; }
    public bool IsTransitioning => isTransitioning;

    public event Action<int, MineFloorData> OnFloorLoaded;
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

            OnFloorLoaded?.Invoke(floorNumber, floorData);
            Debug.Log($"[MineSystem] Đã khởi tạo Tầng {floorNumber} (Map: {Session.selectedMapId}, Fallback: {generated.UsedFallback}).");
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
        OnFloorRockBroken?.Invoke(brokenRock);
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
