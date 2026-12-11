using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// Component gắn ở Root của mỗi Mine Map Prefab.
// Cung cấp tham chiếu Tilemap, CameraBounds và tự động thu thập danh sách MineSpawnPoint con.
public class MineMapInstance : MonoBehaviour
{
    [Header("Grid & Tilemaps")]
    [SerializeField] private Grid mapGrid;
    [SerializeField] private Tilemap floorTilemap;
    [SerializeField] private Tilemap wallTilemap;

    [Header("Camera Bounds")]
    [SerializeField] private Transform cameraClampMin;
    [SerializeField] private Transform cameraClampMax;

    [Header("Static Props")]
    [SerializeField] private MineReturnDoor returnDoor;

    private readonly List<MineSpawnPoint> entryPoints = new List<MineSpawnPoint>();
    private readonly List<MineSpawnPoint> exitPoints = new List<MineSpawnPoint>();
    private readonly List<MineSpawnPoint> rockPoints = new List<MineSpawnPoint>();
    private readonly List<MineSpawnPoint> orePoints = new List<MineSpawnPoint>();
    private readonly List<MineSpawnPoint> enemyPoints = new List<MineSpawnPoint>();
    private readonly List<MineSpawnPoint> rewardChestPoints = new List<MineSpawnPoint>();

    public Grid MapGrid => mapGrid;
    public Tilemap FloorTilemap => floorTilemap;
    public Tilemap WallTilemap => wallTilemap;
    public Transform CameraClampMin => cameraClampMin;
    public Transform CameraClampMax => cameraClampMax;
    public MineReturnDoor ReturnDoor => returnDoor;

    public MineSpawnPoint EntryPoint => entryPoints.Count > 0 ? entryPoints[0] : null;
    public int EntryPointCount => entryPoints.Count;
    public IReadOnlyList<MineSpawnPoint> ExitPoints => exitPoints;
    public IReadOnlyList<MineSpawnPoint> RockPoints => rockPoints;
    public IReadOnlyList<MineSpawnPoint> OrePoints => orePoints;
    public IReadOnlyList<MineSpawnPoint> EnemyPoints => enemyPoints;
    public IReadOnlyList<MineSpawnPoint> RewardChestPoints => rewardChestPoints;

    public void ConfigureReferences(
        Grid grid,
        Tilemap floor,
        Tilemap wall,
        Transform clampMin,
        Transform clampMax,
        MineReturnDoor door)
    {
        mapGrid = grid;
        floorTilemap = floor;
        wallTilemap = wall;
        cameraClampMin = clampMin;
        cameraClampMax = clampMax;
        returnDoor = door;
    }

    public void CollectSpawnPoints()
    {
        entryPoints.Clear();
        exitPoints.Clear();
        rockPoints.Clear();
        orePoints.Clear();
        enemyPoints.Clear();
        rewardChestPoints.Clear();

        if (mapGrid == null) mapGrid = GetComponentInChildren<Grid>();
        if (returnDoor == null) returnDoor = GetComponentInChildren<MineReturnDoor>();

        MineSpawnPoint[] points = GetComponentsInChildren<MineSpawnPoint>(includeInactive: false);
        for (int i = 0; i < points.Length; i++)
        {
            MineSpawnPoint point = points[i];
            if (point == null) continue;

            switch (point.PointType)
            {
                case MineSpawnPointType.Entry:
                    entryPoints.Add(point);
                    break;
                case MineSpawnPointType.Exit:
                    exitPoints.Add(point);
                    break;
                case MineSpawnPointType.Rock:
                    rockPoints.Add(point);
                    break;
                case MineSpawnPointType.Ore:
                    orePoints.Add(point);
                    break;
                case MineSpawnPointType.Enemy:
                    enemyPoints.Add(point);
                    break;
                case MineSpawnPointType.RewardChest:
                    rewardChestPoints.Add(point);
                    break;
            }
        }
    }

    public Vector3Int WorldToCell(Vector3 worldPosition)
    {
        if (floorTilemap != null)
        {
            return floorTilemap.WorldToCell(new Vector3(worldPosition.x, worldPosition.y, 0f));
        }

        if (mapGrid != null)
        {
            return mapGrid.WorldToCell(new Vector3(worldPosition.x, worldPosition.y, 0f));
        }

        return Vector3Int.RoundToInt(worldPosition);
    }

    public Vector3 GetCellCenterWorld(Vector3Int cell)
    {
        if (floorTilemap != null)
        {
            return floorTilemap.GetCellCenterWorld(cell);
        }

        if (mapGrid != null)
        {
            return mapGrid.GetCellCenterWorld(cell);
        }

        return new Vector3(cell.x + 0.5f, cell.y + 0.5f, 0f);
    }

    public bool IsFloorCell(Vector3Int cell)
    {
        return floorTilemap != null && floorTilemap.HasTile(cell);
    }

    public bool IsWallCell(Vector3Int cell)
    {
        return wallTilemap != null && wallTilemap.HasTile(cell);
    }

    public bool IsStructurallyWalkable(Vector3Int cell)
    {
        return IsFloorCell(cell) && !IsWallCell(cell);
    }
}
