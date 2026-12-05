using UnityEngine;

// Trạng thái tạm thời của một chuyến đi hầm mỏ (Temporary Session).
// Được reset mỗi khi người chơi rời hầm hoặc bắt đầu chuyến đi mới; không lưu lâu dài.
public class MineSessionData
{
    public int currentFloor;
    public string selectedMapId;
    public int initialRockCount;
    public int remainingRockCount;
    public int rocksBrokenCount;
    public int aliveEnemyCount;
    public bool exitUnlocked;
    public bool exitSpawned;
    public Vector3 exitWorldPosition;
    public bool rewardClaimedInCurrentFloor;

    public void Reset(int startFloor)
    {
        currentFloor = Mathf.Max(1, startFloor);
        selectedMapId = string.Empty;
        ResetFloorState();
    }

    public void ResetFloorState()
    {
        initialRockCount = 0;
        remainingRockCount = 0;
        rocksBrokenCount = 0;
        aliveEnemyCount = 0;
        exitUnlocked = false;
        exitSpawned = false;
        exitWorldPosition = Vector3.zero;
        rewardClaimedInCurrentFloor = false;
    }
}
