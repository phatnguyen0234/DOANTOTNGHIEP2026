#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Công cụ test Backdoor Exit trong hầm mỏ (chỉ biên dịch ở Editor / Development Build).
// Khi bật, tự động mở sẵn 1 cầu thang lối xuống ngay cạnh EntryPoint mỗi khi vào tầng mới,
// tách biệt hoàn toàn với cầu thang thật của MineExitController để không làm ảnh hưởng logic gameplay.
public class MineBackdoorExitTester : MonoBehaviour
{
    public const string EditorPrefsKey = "DOAN_Mine_BackdoorExitEnabled";
    private const KeyCode ToggleKey = KeyCode.F8;

    private static readonly Color BackdoorTint = new Color(0.45f, 0.95f, 1f, 1f);

    private static readonly Vector3Int[] PrimaryOffsets =
    {
        Vector3Int.right,
        Vector3Int.left,
        Vector3Int.down,
        Vector3Int.up
    };

    private static readonly Vector3Int[] DiagonalOffsets =
    {
        new Vector3Int(1, -1, 0),
        new Vector3Int(-1, -1, 0),
        new Vector3Int(1, 1, 0),
        new Vector3Int(-1, 1, 0)
    };

    private static bool isEnabledCached;
    private static bool hasLoadedPref;
    private static bool sceneHookRegistered;
    private static MineBackdoorExitTester activeInstance;

    public static bool IsEnabled
    {
        get
        {
            EnsurePrefLoaded();
            return isEnabledCached;
        }
    }

    public MineExitLadder CurrentBackdoorLadder { get; private set; }
    public Vector3Int? CurrentBackdoorCell { get; private set; }

    private MineSystem boundSystem;

    public static void SetEnabled(bool enabled, bool showToast = false)
    {
        EnsurePrefLoaded();
        bool changed = isEnabledCached != enabled;
        isEnabledCached = enabled;

#if UNITY_EDITOR
        UnityEditor.EditorPrefs.SetBool(EditorPrefsKey, enabled);
#endif

        if (activeInstance != null)
        {
            activeInstance.RefreshForCurrentFloor();
            if (showToast && MineToastUI.Instance != null)
            {
                string stateLabel = enabled ? "BẬT (mở cạnh cửa vào)" : "TẮT";
                MineToastUI.Instance.ShowToast($"[Test] Backdoor Exit: {stateLabel}", enabled ? MineToastType.Good : MineToastType.Info);
            }
        }

        if (changed)
        {
            Debug.Log($"[MineBackdoorExitTester] Backdoor Exit {(enabled ? "BẬT" : "TẮT")}.");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        if (sceneHookRegistered)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            sceneHookRegistered = false;
        }

        activeInstance = null;
        hasLoadedPref = false;
        isEnabledCached = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsurePrefLoaded();

        if (!sceneHookRegistered)
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            sceneHookRegistered = true;
        }

        TryAttachToActiveMineSystem();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryAttachToActiveMineSystem();
    }

    private static void TryAttachToActiveMineSystem()
    {
        MineSystem system = MineSystem.Instance != null
            ? MineSystem.Instance
            : FindAnyObjectByType<MineSystem>();

        if (system == null) return;

        MineBackdoorExitTester existing = system.GetComponent<MineBackdoorExitTester>();
        if (existing == null)
        {
            existing = system.gameObject.AddComponent<MineBackdoorExitTester>();
        }

        activeInstance = existing;
    }

    private static void EnsurePrefLoaded()
    {
        if (hasLoadedPref) return;
        hasLoadedPref = true;
#if UNITY_EDITOR
        isEnabledCached = UnityEditor.EditorPrefs.GetBool(EditorPrefsKey, false);
#else
        isEnabledCached = false;
#endif
    }

    private void Awake()
    {
        activeInstance = this;
        EnsurePrefLoaded();
    }

    private void Start()
    {
        BindMineSystem();
        RefreshForCurrentFloor();
    }

    private void Update()
    {
        // [MP-HOOK] Gate the mine debug shortcut.
        if (GameplayInputGate.CanRead && Input.GetKeyDown(ToggleKey))
        {
            SetEnabled(!IsEnabled, showToast: true);
        }
    }

    private void OnDestroy()
    {
        UnbindMineSystem();
        ClearBackdoorLadder();

        if (activeInstance == this)
        {
            activeInstance = null;
        }
    }

    public void RefreshForCurrentFloor()
    {
        if (!IsEnabled)
        {
            ClearBackdoorLadder();
            return;
        }

        BindMineSystem();
        if (boundSystem == null || boundSystem.CurrentFloorData == null || boundSystem.CurrentMapResult == null)
        {
            return;
        }

        SpawnBackdoorForFloor(boundSystem.CurrentFloorData, boundSystem.CurrentMapResult);
    }

    private void BindMineSystem()
    {
        if (boundSystem != null) return;

        boundSystem = GetComponent<MineSystem>();
        if (boundSystem == null)
        {
            boundSystem = MineSystem.Instance != null ? MineSystem.Instance : FindAnyObjectByType<MineSystem>();
        }

        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundSystem.OnFloorLoaded += HandleFloorLoaded;
            boundSystem.OnMineExited -= HandleMineExited;
            boundSystem.OnMineExited += HandleMineExited;
        }
    }

    private void UnbindMineSystem()
    {
        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundSystem.OnMineExited -= HandleMineExited;
            boundSystem = null;
        }
    }

    private void HandleFloorLoaded(int floorNumber, MineFloorData floorData)
    {
        ClearBackdoorLadder();

        if (!IsEnabled || boundSystem == null) return;
        SpawnBackdoorForFloor(floorData, boundSystem.CurrentMapResult);
    }

    private void HandleMineExited()
    {
        ClearBackdoorLadder();
    }

    private void SpawnBackdoorForFloor(MineFloorData floorData, MineGeneratedMapResult mapResult)
    {
        ClearBackdoorLadder();

        if (boundSystem == null || floorData == null || mapResult == null || mapResult.MapInstance == null)
        {
            return;
        }

        int floorNumber = floorData.FloorNumber;
        bool hasNextFloor = boundSystem.FloorDatabase != null && boundSystem.FloorDatabase.HasFloor(floorNumber + 1);
        if (!hasNextFloor)
        {
            Debug.Log($"[MineBackdoorExitTester] Tầng {floorNumber} là tầng cuối cùng — không mở Backdoor Exit.");
            return;
        }

        MineMapInstance map = mapResult.MapInstance;
        if (!TryResolveBackdoorCell(map, mapResult, boundSystem.ExitController, out Vector3Int targetCell))
        {
            Debug.LogWarning($"[MineBackdoorExitTester] Không tìm được ô hợp lệ gần Entry cho Backdoor Exit tại Tầng {floorNumber}.");
            return;
        }

        Vector3 worldPos = map.GetCellCenterWorld(targetCell);
        MineExitLadder prefab = boundSystem.ExitController != null ? boundSystem.ExitController.ExitLadderPrefab : null;
        CurrentBackdoorLadder = CreateBackdoorLadderInstance(prefab, worldPos, map.transform);
        CurrentBackdoorCell = targetCell;

        if (CurrentBackdoorLadder != null)
        {
            CurrentBackdoorLadder.name = $"MineExitLadder_BackdoorTest_F{floorNumber}";
            ApplyBackdoorVisualTint(CurrentBackdoorLadder);
            Debug.Log($"[MineBackdoorExitTester] Đã mở Backdoor Exit tại ô {targetCell} (Tầng {floorNumber} -> Tầng {floorNumber + 1}). Nhấn {ToggleKey} để bật/tắt.");
        }
    }

    private void ClearBackdoorLadder()
    {
        if (CurrentBackdoorLadder != null)
        {
            Destroy(CurrentBackdoorLadder.gameObject);
            CurrentBackdoorLadder = null;
        }
        CurrentBackdoorCell = null;
    }

    private static MineExitLadder CreateBackdoorLadderInstance(MineExitLadder prefab, Vector3 worldPos, Transform parent)
    {
        if (prefab != null)
        {
            return Instantiate(prefab, worldPos, Quaternion.identity, parent);
        }

        GameObject fallbackGo = new GameObject("MineExitLadder_BackdoorFallback");
        fallbackGo.transform.SetParent(parent, false);
        fallbackGo.transform.position = worldPos;

        int interactableLayer = LayerMask.NameToLayer("Interactable");
        if (interactableLayer >= 0) fallbackGo.layer = interactableLayer;

        BoxCollider2D col = fallbackGo.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(1.8f, 1.8f);

        return fallbackGo.AddComponent<MineExitLadder>();
    }

    private static void ApplyBackdoorVisualTint(MineExitLadder ladder)
    {
        SpriteRenderer[] renderers = ladder.GetComponentsInChildren<SpriteRenderer>(includeInactive: true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                renderers[i].color = BackdoorTint;
            }
        }
    }

    // Tìm ô hợp lệ gần EntryPoint nhất (ưu tiên 4 hướng kề -> 4 hướng chéo -> mở rộng bán kính 2..8).
    // Tách thành hàm tĩnh thuần để bộ kiểm thử EditMode có thể kiểm chứng trực tiếp trên mọi Map Layout.
    public static bool TryResolveBackdoorCell(
        MineMapInstance map,
        MineGeneratedMapResult mapResult,
        MineExitController exitController,
        out Vector3Int resultCell)
    {
        resultCell = Vector3Int.zero;
        if (map == null) return false;

        Vector3Int entryCell = ResolveEntryCell(map, mapResult);
        HashSet<Vector3Int> blocked = BuildBlockedCells(map, mapResult, exitController, entryCell);
        HashSet<Vector3Int> reachable = mapResult != null && mapResult.ValidationResult != null && mapResult.ValidationResult.ReachableCells.Count > 0
            ? mapResult.ValidationResult.ReachableCells
            : null;

        // Ưu tiên 1: 4 ô kề trực tiếp quanh Entry (Right -> Left -> Down -> Up)
        for (int i = 0; i < PrimaryOffsets.Length; i++)
        {
            Vector3Int candidate = entryCell + PrimaryOffsets[i];
            if (IsCellSafeForBackdoor(map, candidate, blocked, reachable))
            {
                resultCell = candidate;
                return true;
            }
        }

        // Ưu tiên 2: 4 ô chéo ngay quanh Entry (khoảng cách ~1.41, vẫn trong tầm tương tác 2.5f)
        for (int i = 0; i < DiagonalOffsets.Length; i++)
        {
            Vector3Int candidate = entryCell + DiagonalOffsets[i];
            if (IsCellSafeForBackdoor(map, candidate, blocked, reachable))
            {
                resultCell = candidate;
                return true;
            }
        }

        // Ưu tiên 3: Quét vòng mở rộng bán kính 2..8 quanh Entry
        for (int radius = 2; radius <= 8; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (Mathf.Abs(x) != radius && Mathf.Abs(y) != radius) continue;

                    Vector3Int candidate = new Vector3Int(entryCell.x + x, entryCell.y + y, 0);
                    if (IsCellSafeForBackdoor(map, candidate, blocked, reachable))
                    {
                        resultCell = candidate;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static Vector3Int ResolveEntryCell(MineMapInstance map, MineGeneratedMapResult mapResult)
    {
        if (mapResult != null && mapResult.AppliedPlan != null)
        {
            return mapResult.AppliedPlan.EntryCell;
        }

        if (map.EntryPoint != null)
        {
            return map.WorldToCell(map.EntryPoint.transform.position);
        }

        return Vector3Int.zero;
    }

    private static HashSet<Vector3Int> BuildBlockedCells(
        MineMapInstance map,
        MineGeneratedMapResult mapResult,
        MineExitController exitController,
        Vector3Int entryCell)
    {
        HashSet<Vector3Int> blocked = new HashSet<Vector3Int> { entryCell };

        if (map.ReturnDoor != null)
        {
            blocked.Add(map.WorldToCell(map.ReturnDoor.transform.position));
        }

        if (mapResult != null)
        {
            if (mapResult.AppliedPlan != null)
            {
                MineSpawnPlan plan = mapResult.AppliedPlan;
                if (plan.ReturnDoorCell.HasValue)
                {
                    blocked.Add(plan.ReturnDoorCell.Value);
                }

                if (plan.PlannedRewardChestCell.HasValue)
                {
                    blocked.Add(plan.PlannedRewardChestCell.Value);
                }

                // Khi chạy kiểm thử tĩnh (EditMode), SpawnedRocks có thể rỗng -> tránh cả các ô dự kiến
                if (mapResult.SpawnedRocks.Count == 0)
                {
                    for (int i = 0; i < plan.PlannedRockCells.Count; i++) blocked.Add(plan.PlannedRockCells[i]);
                    for (int i = 0; i < plan.PlannedOreCells.Count; i++) blocked.Add(plan.PlannedOreCells[i]);
                }
            }

            for (int i = 0; i < mapResult.SpawnedRocks.Count; i++)
            {
                Rock rock = mapResult.SpawnedRocks[i];
                if (rock != null && !rock.IsBroken)
                {
                    blocked.Add(map.WorldToCell(rock.transform.position));
                }
            }
        }

        if (exitController != null && exitController.CurrentExitLadder != null)
        {
            blocked.Add(map.WorldToCell(exitController.CurrentExitLadder.transform.position));
        }

        return blocked;
    }

    private static bool IsCellSafeForBackdoor(
        MineMapInstance map,
        Vector3Int cell,
        HashSet<Vector3Int> blocked,
        HashSet<Vector3Int> reachable)
    {
        if (!map.IsStructurallyWalkable(cell)) return false;
        if (blocked != null && blocked.Contains(cell)) return false;
        if (reachable != null && !reachable.Contains(cell)) return false;
        return true;
    }
}
#endif
