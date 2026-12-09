using System.Collections.Generic;
using UnityEngine;

// Cơ sở dữ liệu tập trung quản lý danh sách tầng hầm mỏ và các mốc thang máy.
[CreateAssetMenu(fileName = "MineFloorDatabase", menuName = "Mining/Mine Floor Database")]
public class MineFloorDatabase : ScriptableObject
{
    [Tooltip("Danh sách cấu hình các tầng hầm mỏ; tổng số tầng = MaxFloorNumber.")]
    [SerializeField] private List<MineFloorData> floors = new List<MineFloorData>();

    [Tooltip("Các mốc tầng thang máy hỗ trợ trong hầm mỏ.")]
    [SerializeField] private int[] elevatorMilestones = new int[] { 1, 5 };

    public IReadOnlyList<MineFloorData> Floors => floors;
    public IReadOnlyList<int> ElevatorMilestones => elevatorMilestones;

    public int MaxFloorNumber
    {
        get
        {
            int max = 0;
            for (int i = 0; i < floors.Count; i++)
            {
                if (floors[i] != null && floors[i].FloorNumber > max)
                {
                    max = floors[i].FloorNumber;
                }
            }
            return max;
        }
    }

    public MineFloorData GetFloorData(int floorNumber)
    {
        for (int i = 0; i < floors.Count; i++)
        {
            MineFloorData floor = floors[i];
            if (floor != null && floor.FloorNumber == floorNumber)
            {
                return floor;
            }
        }
        return null;
    }

    public bool HasFloor(int floorNumber)
    {
        return GetFloorData(floorNumber) != null;
    }
}
