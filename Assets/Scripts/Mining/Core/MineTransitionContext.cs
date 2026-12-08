using System;
using UnityEngine;

// Cầu nối dữ liệu nhẹ khi chuyển Scene giữa Main (nông trại) và Mine (hầm mỏ).
// Tự động reset khi Enter Play Mode không reload domain.
public static class MineTransitionContext
{
    public static int PendingStartFloor = 1;
    public static string ReturnSceneName = "Main";
    public static string ReturnEntranceId = "MineEntrance";
    public static bool IsInMine = false;

    // Tách riêng 2 cờ tiêu thụ độc lập để SaveManager (order 0) và MineEntrance (order 100)
    // không bao giờ xóa mất cờ của nhau khi rời hầm mỏ quay về Main.unity.
    public static bool PendingPreserveMineSessionOnLoad = false;
    public static bool PendingReturnEntranceSpawn = false;

    public static bool IsReturningFromMine
    {
        get => PendingPreserveMineSessionOnLoad || PendingReturnEntranceSpawn;
        set
        {
            PendingPreserveMineSessionOnLoad = value;
            PendingReturnEntranceSpawn = value;
        }
    }

    public static void MarkReturningFromMine()
    {
        PendingPreserveMineSessionOnLoad = true;
        PendingReturnEntranceSpawn = true;
        IsInMine = false;
    }

    public static void ClearReturnFlags()
    {
        PendingPreserveMineSessionOnLoad = false;
        PendingReturnEntranceSpawn = false;
    }

    public static bool ConsumePreserveMineSessionOnLoad()
    {
        if (!PendingPreserveMineSessionOnLoad) return false;
        PendingPreserveMineSessionOnLoad = false;
        return true;
    }

    public static bool ConsumeReturnEntranceSpawn(string entranceId)
    {
        if (!PendingReturnEntranceSpawn) return false;
        if (!string.IsNullOrEmpty(ReturnEntranceId) && ReturnEntranceId != entranceId)
        {
            return false;
        }

        PendingReturnEntranceSpawn = false;
        return true;
    }

    // Hook Loose-Coupling để Phase 5 (MineProgressService) cung cấp dữ liệu tiến độ cho UI Phase 6
    // mà không tạo phụ thuộc cứng giữa UI và hệ thống Save/Progress.
    public static Func<int> DeepestFloorProvider;
    public static Func<int> HighestElevatorFloorProvider;

    public static int GetDeepestFloorReached()
    {
        return DeepestFloorProvider != null ? Mathf.Max(0, DeepestFloorProvider()) : 0;
    }

    public static int GetHighestElevatorFloor()
    {
        return HighestElevatorFloorProvider != null ? Mathf.Max(1, HighestElevatorFloorProvider()) : 1;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        PendingStartFloor = 1;
        ReturnSceneName = "Main";
        ReturnEntranceId = "MineEntrance";
        PendingPreserveMineSessionOnLoad = false;
        PendingReturnEntranceSpawn = false;
        IsInMine = false;
        DeepestFloorProvider = null;
        HighestElevatorFloorProvider = null;
    }
}
