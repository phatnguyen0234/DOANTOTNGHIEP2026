using System;
using System.Collections.Generic;
using UnityEngine;

// Quản lý trạng thái điều kiện mở lối xuống tầng tiếp theo và các cơ chế Anti-softlock.
// Hỗ trợ Immediate (Safe), BreakRocksChance (Normal) và ClearAllEnemies (sẵn sàng cho Phase 4).
public class MineExitController : MonoBehaviour
{
    [Header("Prefab")]
    [Tooltip("Prefab cầu thang lối xuống (MineExitLadder.prefab).")]
    [SerializeField] private MineExitLadder exitLadderPrefab;

    public int AliveEnemyCount { get; private set; }
    public int RemainingRockCount { get; private set; }
    public int RocksBrokenCount { get; private set; }
    public bool ExitUnlocked { get; private set; }
    public bool ExitSpawned { get; private set; }
    public MineExitLadder CurrentExitLadder { get; private set; }

    public event Action<Vector3> OnExitSpawned;

    private MineFloorData currentFloorData;
    private MineGeneratedMapResult currentMapResult;
    private bool hasNextFloor;
    private readonly HashSet<Rock> liveRocks = new HashSet<Rock>();

    public void ConfigurePrefab(MineExitLadder prefab)
    {
        exitLadderPrefab = prefab;
    }

    public void InitializeFloor(
        MineFloorData floorData,
        MineGeneratedMapResult mapResult,
        bool hasNextFloorAvailable,
        int initialEnemyCount = 0)
    {
        CleanupFloor();

        currentFloorData = floorData;
        currentMapResult = mapResult;
        hasNextFloor = hasNextFloorAvailable;

        if (mapResult != null && mapResult.SpawnedRocks != null)
        {
            for (int i = 0; i < mapResult.SpawnedRocks.Count; i++)
            {
                Rock rock = mapResult.SpawnedRocks[i];
                if (rock != null && !rock.IsBroken)
                {
                    liveRocks.Add(rock);
                }
            }
        }

        RemainingRockCount = liveRocks.Count;
        RocksBrokenCount = 0;
        AliveEnemyCount = Mathf.Max(0, initialEnemyCount);

        // Tầng cuối hoặc tầng Reward không sinh cầu thang đi tiếp
        if (!hasNextFloor || currentFloorData == null || currentFloorData.FloorType == MineFloorType.Reward)
        {
            return;
        }

        // Mở lối xuống ngay lập tức với tầng Safe (Immediate) hoặc Anti-softlock khi 0 đá / 0 quái
        bool openImmediately =
            currentFloorData.ExitCondition == MineExitConditionType.Immediate ||
            (currentFloorData.ExitCondition == MineExitConditionType.BreakRocksChance && RemainingRockCount <= 0) ||
            (currentFloorData.ExitCondition == MineExitConditionType.ClearAllEnemies && AliveEnemyCount <= 0);

        if (openImmediately)
        {
            UnlockAndSpawnExit(preferredWorldPos: null);
        }
    }

    public void NotifyRockBroken(Rock brokenRock)
    {
        if (brokenRock != null)
        {
            liveRocks.Remove(brokenRock);
        }

        RocksBrokenCount++;
        RemainingRockCount = liveRocks.Count;

        if (ExitSpawned || !hasNextFloor || currentFloorData == null) return;
        if (currentFloorData.ExitCondition != MineExitConditionType.BreakRocksChance) return;

        // Anti-softlock: đạt ngưỡng đảm bảo HOẶC đã phá hết đá -> bắt buộc mở 100%
        bool hitGuaranteedThreshold = RocksBrokenCount >= currentFloorData.GuaranteedExitAfterRocksBroken;
        bool noRocksLeft = RemainingRockCount <= 0;
        bool rngSuccess = UnityEngine.Random.value <= currentFloorData.ExitChancePerRock;

        if (hitGuaranteedThreshold || noRocksLeft || rngSuccess)
        {
            Vector3? preferredPos = brokenRock != null ? (Vector3?)brokenRock.GetDropPosition() : null;
            UnlockAndSpawnExit(preferredPos);
        }
    }

    // API sẵn sàng cho Phase 4 (Enemy Integration & ClearEnemies)
    public void NotifyEnemyDied(Vector3 deathWorldPos)
    {
        AliveEnemyCount = Mathf.Max(0, AliveEnemyCount - 1);

        if (ExitSpawned || !hasNextFloor || currentFloorData == null) return;
        if (currentFloorData.ExitCondition != MineExitConditionType.ClearAllEnemies) return;

        if (AliveEnemyCount <= 0)
        {
            UnlockAndSpawnExit(deathWorldPos);
        }
    }

    // Anti-softlock phòng vệ cho Phase 4 nếu Enemy bị hủy bất thường mà bỏ sót sự kiện
    public void SyncAliveEnemyCount(int actualAliveCount, Vector3? fallbackPos = null)
    {
        AliveEnemyCount = Mathf.Max(0, actualAliveCount);

        if (ExitSpawned || !hasNextFloor || currentFloorData == null) return;
        if (currentFloorData.ExitCondition == MineExitConditionType.ClearAllEnemies && AliveEnemyCount <= 0)
        {
            UnlockAndSpawnExit(fallbackPos);
        }
    }

    public void CleanupFloor()
    {
        if (CurrentExitLadder != null)
        {
            Destroy(CurrentExitLadder.gameObject);
            CurrentExitLadder = null;
        }

        liveRocks.Clear();
        currentFloorData = null;
        currentMapResult = null;
        hasNextFloor = false;

        AliveEnemyCount = 0;
        RemainingRockCount = 0;
        RocksBrokenCount = 0;
        ExitUnlocked = false;
        ExitSpawned = false;
    }

    private void UnlockAndSpawnExit(Vector3? preferredWorldPos)
    {
        if (ExitSpawned || currentMapResult == null || currentMapResult.MapInstance == null) return;

        ExitUnlocked = true;

        MineMapInstance map = currentMapResult.MapInstance;
        if (!TryResolveExitCell(map, preferredWorldPos, out Vector3Int exitCell))
        {
            Debug.LogError("[MineExitController] Không thể tìm thấy ô hợp lệ để sinh ExitLadder!");
            return;
        }

        Vector3 exitWorldPos = map.GetCellCenterWorld(exitCell);
        CurrentExitLadder = CreateExitLadderInstance(exitWorldPos, map.transform);
        ExitSpawned = CurrentExitLadder != null;

        if (!ExitSpawned) return;

        if (MineSystem.Instance != null && MineSystem.Instance.Session != null)
        {
            MineSystem.Instance.Session.exitUnlocked = true;
            MineSystem.Instance.Session.exitSpawned = true;
            MineSystem.Instance.Session.exitWorldPosition = exitWorldPos;
        }

        if (MineToastUI.Instance != null)
        {
            MineToastUI.Instance.ShowToast("Lối xuống tầng tiếp theo đã xuất hiện!", MineToastType.Good);
        }
        else
        {
            RanchFeedback.Text(exitWorldPos, "Lối xuống đã xuất hiện!", RanchFeedback.Good);
        }

        OnExitSpawned?.Invoke(exitWorldPos);
    }

    private MineExitLadder CreateExitLadderInstance(Vector3 worldPos, Transform parent)
    {
        if (exitLadderPrefab != null)
        {
            return Instantiate(exitLadderPrefab, worldPos, Quaternion.identity, parent);
        }

        // Fallback an toàn nếu chưa gán prefab trong Inspector
        Debug.LogWarning("[MineExitController] Chưa gán exitLadderPrefab! Đang tạo MineExitLadder fallback runtime.");
        GameObject fallbackGo = new GameObject("MineExitLadder_Fallback");
        fallbackGo.transform.SetParent(parent, false);
        fallbackGo.transform.position = worldPos;

        int interactableLayer = LayerMask.NameToLayer("Interactable");
        if (interactableLayer >= 0) fallbackGo.layer = interactableLayer;

        BoxCollider2D col = fallbackGo.AddComponent<BoxCollider2D>();
        col.isTrigger = true;
        col.size = new Vector2(1.8f, 1.8f);

        return fallbackGo.AddComponent<MineExitLadder>();
    }

    private bool TryResolveExitCell(MineMapInstance map, Vector3? preferredWorldPos, out Vector3Int resultCell)
    {
        Vector3Int entryCell = currentMapResult.AppliedPlan != null
            ? currentMapResult.AppliedPlan.EntryCell
            : (map.EntryPoint != null ? map.WorldToCell(map.EntryPoint.transform.position) : Vector3Int.zero);

        HashSet<Vector3Int> blocked = BuildBlockedCells(map, entryCell);
        HashSet<Vector3Int> reachable = currentMapResult.ValidationResult != null
            ? currentMapResult.ValidationResult.ReachableCells
            : null;

        // Ưu tiên 1: Ngay tại vị trí đá vừa vỡ / quái vừa chết (nếu hợp lệ & có đường đi BFS)
        if (preferredWorldPos.HasValue)
        {
            Vector3Int preferredCell = map.WorldToCell(preferredWorldPos.Value);
            if (IsCellSafeForExit(map, preferredCell, blocked, reachable))
            {
                resultCell = preferredCell;
                return true;
            }
        }

        // Ưu tiên 2: Một trong các ValidExitCells của Map Prefab đang trống
        if (currentMapResult.ValidExitCells != null)
        {
            for (int i = 0; i < currentMapResult.ValidExitCells.Count; i++)
            {
                Vector3Int candidate = currentMapResult.ValidExitCells[i];
                if (IsCellSafeForExit(map, candidate, blocked, reachable))
                {
                    resultCell = candidate;
                    return true;
                }
            }
        }

        // Ưu tiên 3: Tìm ô walkable & reachable gần điểm mong muốn hoặc gần Entry nhất
        Vector3Int anchor = preferredWorldPos.HasValue ? map.WorldToCell(preferredWorldPos.Value) : entryCell;
        if (TryFindNearestSafeExitCell(map, anchor, blocked, reachable, maxRadius: 12, out Vector3Int nearCell))
        {
            resultCell = nearCell;
            return true;
        }

        // Ưu tiên 4 (Fallback tối hậu chống kẹt): Ô đệm ngay dưới Entry hoặc chính Entry
        Vector3Int entryBuffer = entryCell + Vector3Int.down;
        if (map.IsStructurallyWalkable(entryBuffer))
        {
            resultCell = entryBuffer;
            return true;
        }

        resultCell = entryCell;
        return true;
    }

    private HashSet<Vector3Int> BuildBlockedCells(MineMapInstance map, Vector3Int entryCell)
    {
        HashSet<Vector3Int> blocked = new HashSet<Vector3Int> { entryCell };

        if (currentMapResult.AppliedPlan != null && currentMapResult.AppliedPlan.ReturnDoorCell.HasValue)
        {
            blocked.Add(currentMapResult.AppliedPlan.ReturnDoorCell.Value);
        }

        if (currentMapResult.AppliedPlan != null && currentMapResult.AppliedPlan.PlannedRewardChestCell.HasValue)
        {
            blocked.Add(currentMapResult.AppliedPlan.PlannedRewardChestCell.Value);
        }

        foreach (Rock rock in liveRocks)
        {
            if (rock != null && !rock.IsBroken)
            {
                blocked.Add(map.WorldToCell(rock.transform.position));
            }
        }

        return blocked;
    }

    private static bool IsCellSafeForExit(
        MineMapInstance map,
        Vector3Int cell,
        HashSet<Vector3Int> blocked,
        HashSet<Vector3Int> reachable)
    {
        if (!map.IsStructurallyWalkable(cell)) return false;
        if (blocked != null && blocked.Contains(cell)) return false;
        if (reachable != null && reachable.Count > 0 && !reachable.Contains(cell)) return false;
        return true;
    }

    private static bool TryFindNearestSafeExitCell(
        MineMapInstance map,
        Vector3Int origin,
        HashSet<Vector3Int> blocked,
        HashSet<Vector3Int> reachable,
        int maxRadius,
        out Vector3Int result)
    {
        result = origin;
        if (IsCellSafeForExit(map, origin, blocked, reachable))
        {
            return true;
        }

        for (int radius = 1; radius <= maxRadius; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (Mathf.Abs(x) != radius && Mathf.Abs(y) != radius) continue;

                    Vector3Int candidate = new Vector3Int(origin.x + x, origin.y + y, 0);
                    if (IsCellSafeForExit(map, candidate, blocked, reachable))
                    {
                        result = candidate;
                        return true;
                    }
                }
            }
        }

        return false;
    }
}
