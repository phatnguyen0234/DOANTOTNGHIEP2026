using System;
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
    public event Action OnMineExited;

    private bool isTransitioning = false;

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

        int startFloor = Mathf.Max(1, MineTransitionContext.PendingStartFloor);
        Session.Reset(startFloor);
        LoadFloor(startFloor);
    }

    private void OnDestroy()
    {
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

        if (mapGenerator != null)
        {
            mapGenerator.ClearCurrentMap();
        }

        string returnScene = string.IsNullOrEmpty(MineTransitionContext.ReturnSceneName)
            ? "Main"
            : MineTransitionContext.ReturnSceneName;

        SceneManager.LoadScene(returnScene);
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
