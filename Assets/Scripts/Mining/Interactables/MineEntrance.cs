using UnityEngine;
using UnityEngine.SceneManagement;

// Cửa vào hầm mỏ đặt trên Scene Main (Layer 8: Interactable).
// DefaultExecutionOrder(100) đảm bảo Start() chạy SAU SaveManager.LoadGame(),
// giúp đặt Player chính xác trước cửa hầm khi quay về từ Mine.unity.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(Collider2D))]
public class MineEntrance : MonoBehaviour, IInteractable
{
    [Header("Entrance Settings")]
    [SerializeField] private string entranceId = "MineEntrance";
    [SerializeField] private string mineSceneName = "Mine";
    [SerializeField, Min(1)] private int defaultStartFloor = 1;
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.5f;

    [Header("Optional Database (UI Phase 6)")]
    [Tooltip("MineFloorDatabase để hiển thị mốc thang máy và tổng số tầng trên UI.")]
    [SerializeField] private MineFloorDatabase floorDatabase;

    [Header("Return Spawn")]
    [Tooltip("Vị trí đặt Player khi quay về từ hầm mỏ.")]
    [SerializeField] private Transform returnSpawnPoint;

    private bool isEntering = false;

    public string InteractionPrompt => "Vào Hầm Mỏ";
    public MineFloorDatabase FloorDatabase => floorDatabase;

    private void Start()
    {
        if (MineTransitionContext.ConsumeReturnEntranceSpawn(entranceId))
        {
            if (PlayerMovement.instance != null)
            {
                Vector3 spawnPos = returnSpawnPoint != null
                    ? returnSpawnPoint.position
                    : transform.position + Vector3.down * 1.5f;

                PlayerMovement.instance.transform.position = spawnPos;
                PlayerMovement.instance.SetFacingDirection(Vector2.down);
                PlayerMovement.instance.SetMovementLocked(false);
            }

            // Tự lưu khi rời hầm: ghi lại vật phẩm/tiến độ thu được dưới mỏ cùng vị trí trước cửa hầm
            if (SaveManager.Instance != null)
            {
                SaveManager.Instance.SaveGame();
            }
        }
    }

    public bool CanInteract(GameObject interactor)
    {
        if (isEntering || interactor == null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (MineDoorTrace.IsClickFrame)
                MineDoorTrace.Record($"ENTRANCE_GATE entering={isEntering} missingInteractor={interactor == null}");
#endif
            return false;
        }

        float distance = Vector2.Distance(interactor.transform.position, transform.position);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (MineDoorTrace.IsClickFrame)
            MineDoorTrace.Record($"ENTRANCE_RANGE distance={distance:F3} limit={maxInteractDistance:F3} " +
                $"accepted={distance <= maxInteractDistance}");
#endif
        return distance <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        // [MP-HOOK] BF-11: do not open the mine menu when this session cannot change scenes.
        if (IsSceneChangeBlocked()) return;

        // Ưu tiên mở MineEntranceScreen qua BlitzyUI.UIManager nếu đã có Screen prefab
        if (BlitzyUI.UIManager.Instance != null &&
            Resources.Load<GameObject>($"Prefabs/UI/Screens/{BlitzyUI.ScreenIds.MineEntrance.defaultPrefabName}") != null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (MineDoorTrace.IsCapturing) MineDoorTrace.Record("ENTRANCE_REQUEST MineEntranceScreen");
#endif
            BlitzyUI.Screen.Data data = new BlitzyUI.Screen.Data();
            data.Add("entrance", this);
            if (floorDatabase != null)
            {
                data.Add("database", floorDatabase);
            }
            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.MineEntrance, data);
            return;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (MineDoorTrace.IsCapturing) MineDoorTrace.Record("ENTRANCE_FALLBACK missingManagerOrPrefab");
#endif
        EnterMine(defaultStartFloor);
    }

    public void EnterMine(int startFloor)
    {
        if (isEntering) return;
        // [MP-HOOK] BF-11: check before saving.
        if (IsSceneChangeBlocked()) return;
        isEntering = true;

        MineTransitionContext.PendingStartFloor = Mathf.Max(1, startFloor);
        MineTransitionContext.ReturnSceneName = SceneManager.GetActiveScene().name;
        MineTransitionContext.ReturnEntranceId = entranceId;
        MineTransitionContext.ClearReturnFlags();

        // Tự lưu khi vào hầm: khi quay về, Main.unity được nạp lại và SaveManager.LoadGame() khôi phục
        // TimeManager/SoilManager/RanchManager từ save.json -> phải lưu trước, nếu không mất thay đổi ở nông trại.
        if (SaveManager.Instance != null)
        {
            SaveManager.Instance.SaveGame();
        }

        // [MP-HOOK] BF-11 / BF-13: networked sessions must not use SceneManager.LoadScene (the avatar would be destroyed).
        // Co-op loads the mine for this player only and returns them in front of this entrance.
        bool isLocalArea = LocalAreaTransition.ShouldUseLocalAreas();
        if (!NetworkSceneTransition.LoadScene(mineSceneName, GetReturnSpawnPosition()) || isLocalArea)
        {
            // Co-op keeps Main.unity (and this entrance) loaded, so allow entering again after coming back.
            isEntering = false;
        }
    }

    private Vector3 GetReturnSpawnPosition()
    {
        return returnSpawnPoint != null ? returnSpawnPoint.position : transform.position + Vector3.down * 1.5f;
    }

    // [MP-HOOK] BF-11: same warning as AreaSwitch when the session cannot change scenes.
    private bool IsSceneChangeBlocked()
    {
        bool canLoad = NetworkSceneTransition.CanLoadScene(out string blockedReason);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (MineDoorTrace.IsCapturing)
            MineDoorTrace.Record($"ENTRANCE_SCENE_GATE accepted={canLoad} reason={blockedReason ?? "-"}");
#endif
        if (canLoad) return false;

        Vector3 feedbackPos = PlayerMovement.instance != null ? PlayerMovement.instance.transform.position : transform.position;
        RanchFeedback.Text(feedbackPos + new Vector3(0f, 0.6f, 0f), "Chưa vào được khi đang chơi nhiều người", RanchFeedback.Warn);
        Debug.LogWarning($"[MineEntrance] Cannot load '{mineSceneName}': {blockedReason}");
        return true;
    }

    public void SetReturnSpawnPoint(Transform point)
    {
        returnSpawnPoint = point;
    }

    public void SetFloorDatabase(MineFloorDatabase database)
    {
        floorDatabase = database;
    }
}
