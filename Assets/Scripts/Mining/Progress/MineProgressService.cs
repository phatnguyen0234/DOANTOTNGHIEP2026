using System;
using UnityEngine;

// Dữ liệu tiến độ hầm mỏ được ghi vào save.json (chỉ lưu dữ liệu gốc).
// Save cũ không có khối này → JsonUtility trả về giá trị 0, được hiểu là "chưa xuống hầm".
[Serializable]
public class MineProgressSaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public int deepestFloorReached;
    public int highestElevatorFloor = 1;
}

// Dịch vụ tĩnh theo dõi tiến độ hầm mỏ lâu dài (tầng sâu nhất, mốc thang máy cao nhất).
// Dùng static thay vì MonoBehaviour vì SaveManager chỉ tồn tại ở Main còn tiến độ phát sinh ở scene Mine.
// Tiến độ chỉ tăng: Restore gộp theo Max để việc LoadGame khi quay về Main không ghi đè tiến độ vừa đạt.
public static class MineProgressService
{
    public static int DeepestFloorReached { get; private set; }
    public static int HighestElevatorFloor { get; private set; } = 1;

    // Phát khi tiến độ thay đổi: (tầng sâu nhất, mốc thang máy cao nhất)
    public static event Action<int, int> OnProgressChanged;

    // Ghi nhận người chơi đã đặt chân tới một tầng; mở mốc thang máy nếu tầng là checkpoint.
    public static void RegisterFloorReached(int floorNumber, bool isElevatorCheckpoint)
    {
        if (floorNumber < 1) return;

        bool changed = false;

        if (floorNumber > DeepestFloorReached)
        {
            DeepestFloorReached = floorNumber;
            changed = true;
        }

        if (isElevatorCheckpoint && floorNumber > HighestElevatorFloor)
        {
            HighestElevatorFloor = floorNumber;
            changed = true;
        }

        if (changed)
        {
            OnProgressChanged?.Invoke(DeepestFloorReached, HighestElevatorFloor);
        }
    }

    public static MineProgressSaveData CaptureData()
    {
        return new MineProgressSaveData
        {
            version = MineProgressSaveData.CurrentVersion,
            deepestFloorReached = DeepestFloorReached,
            highestElevatorFloor = HighestElevatorFloor
        };
    }

    // Khôi phục từ save; gộp theo Max để không làm mất tiến độ runtime chưa kịp lưu.
    public static void RestoreData(MineProgressSaveData data)
    {
        if (data == null) return;

        int deepest = Mathf.Max(DeepestFloorReached, Mathf.Max(0, data.deepestFloorReached));
        int elevator = Mathf.Max(HighestElevatorFloor, Mathf.Max(1, data.highestElevatorFloor));

        if (deepest == DeepestFloorReached && elevator == HighestElevatorFloor) return;

        DeepestFloorReached = deepest;
        HighestElevatorFloor = elevator;
        OnProgressChanged?.Invoke(DeepestFloorReached, HighestElevatorFloor);
    }

    // Reset trạng thái tĩnh khi vào Play Mode (hỗ trợ tắt Domain Reload).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        DeepestFloorReached = 0;
        HighestElevatorFloor = 1;
        OnProgressChanged = null;
    }

    // Đăng ký provider cho MineTransitionContext sau khi context đã tự reset ở SubsystemRegistration.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterProviders()
    {
        MineTransitionContext.DeepestFloorProvider = () => DeepestFloorReached;
        MineTransitionContext.HighestElevatorFloorProvider = () => HighestElevatorFloor;
    }
}
