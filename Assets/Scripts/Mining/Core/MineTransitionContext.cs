using UnityEngine;

// Cầu nối dữ liệu nhẹ khi chuyển Scene giữa Main (nông trại) và Mine (hầm mỏ).
// Tự động reset khi Enter Play Mode không reload domain.
public static class MineTransitionContext
{
    public static int PendingStartFloor = 1;
    public static string ReturnSceneName = "Main";
    public static string ReturnEntranceId = "MineEntrance";
    public static bool IsReturningFromMine = false;
    public static bool IsInMine = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        PendingStartFloor = 1;
        ReturnSceneName = "Main";
        ReturnEntranceId = "MineEntrance";
        IsReturningFromMine = false;
        IsInMine = false;
    }
}
