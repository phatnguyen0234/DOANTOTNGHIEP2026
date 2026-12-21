using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using System.IO;
using Unity.Netcode;
using Unity.VisualScripting;

public class SoilManager : MonoBehaviour
{
    [SerializeField] private Tilemap groundTileMap;
    [SerializeField] private Tilemap fertilizerTileMap;
    [SerializeField] private TileBase soilTile;
    [SerializeField] private TileBase soilWetTile;
    [SerializeField] private TileBase speedGroTile;
    [SerializeField] private TileBase retainingSoilTile;
    [SerializeField] private TileBase qualityFertilizer;
    [SerializeField] private List<CropData> cropDataList;
    [SerializeField] private CropTile cropTilePrefab;
    public static SoilManager Instance;
    
    public FarmData currentFarmData;
    public Dictionary<Vector3Int, CropTile> farmCells = new Dictionary<Vector3Int, CropTile>();
    public Dictionary<Vector3Int, Tree> treeCells = new Dictionary<Vector3Int, Tree>();
    public Dictionary<Vector3Int, Rock> rockCells = new Dictionary<Vector3Int, Rock>();
    public Dictionary<string, TileBase> dict = new Dictionary<string, TileBase>();
    public int maxunTillDays = 3;
    public SeasonTileSet seasonTileSet;
    private readonly Dictionary<Vector3Int, TileBase> groundBeforeSoil = new();
    private TimeManager subscribedTime;
    private bool started;

    private void Awake()
    {
        Instance = this;
        BuildTile();
    }

    private void Start()
    {
        started = true;
        SubscribeToDay();
        ReBuildFarm();
        ReBuildTree();
        ReBuildRock();
    }

    private void OnEnable()
    {
        if (!started) return;
        SubscribeToDay();
        // [MP-HOOK] Reconcile when a previously disabled farm is shown again.
        SoilManagerNetworkBridge.Instance?.HydrateAllFromNetworkList();
    }

    private void OnDisable()
    {
        if (subscribedTime != null) subscribedTime.onNewDay -= HandleNewDay;
        subscribedTime = null;
    }

    private void SubscribeToDay()
    {
        subscribedTime = TimeManager.Instance;
        if (subscribedTime != null) subscribedTime.onNewDay += HandleNewDay;
    }

    public bool IsTilled(Vector3Int pos)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        return cell != null && cell.state == FarmCellState.Tilled;
    } 

    public bool IsWithered(Vector3Int pos)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        return cell != null && cell.isWithered == true;
    }

    public bool CanWater(Vector3Int pos)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        return cell != null && cell.state != FarmCellState.Empty && !cell.wateredToday;
    }

    public void Tilled(Vector3Int pos)
    {
        // [MP-HOOK] Prevent tilling soil underneath a placed structure.
        if (PlaceableNetworkBridge.IsStructureAtCell(pos)) return;

        FarmCell cell = currentFarmData.GetCell(pos);
        TileBase tile = groundTileMap.GetTile(pos);
        if (tile == null) return;
        if(cell == null)
        {
            cell = currentFarmData.SetCell(pos);
        }
        if(cell.Till())
        { 
            PaintSoil(pos, soilTile);
            ActManager.instance.Action(QuestType.Till);
        }
        if(tile != soilTile)
        {
            cell.originTile = tile;
            cell.originTileName = tile.name;
        }
    }


    public void PlantCrop(Vector3Int pos, CropData cropData, CropTile cropTile)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        if(cell != null && cell.Plant(cropData.id, cropData.maxStage-1))
        {
            farmCells[pos] = cropTile;
            ActManager.instance.Action(QuestType.Plant);
        }
    }

    public void WaterSoil(Vector3Int pos)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        if (cell == null) return;
        bool watered = cell.wateredToday;
        bool hasCrop = cell.state == FarmCellState.Seeded || cell.state == FarmCellState.Growing;
        if (cell.Water())
        {
            groundTileMap.SetTile(pos, soilWetTile);
        }
        if(!watered && hasCrop)
        {
            ActManager.instance.Action(QuestType.Water);
        }
    }

    public void OnHit(Vector3Int pos, Tree tree)
    {
        TreeCell cell = currentFarmData.GetTreeCell(pos);
        if(cell == null)
        {
            cell = currentFarmData.SetTreeCell(pos, tree.treeId);
        }
        cell.currentDamage = tree.currentDamage;
        cell.isFelled = tree.IsFelled;
    }

    public void OnHitRock(Vector3Int pos)
    {
        RockCell cell = currentFarmData.GetRockCell(pos);
        if (cell == null)
        {
            cell = currentFarmData.SetRockCell(pos);
        }
        cell.isDestroyed = true;
        rockCells.Remove(pos);
    }

    public void BuildTile()
    {
        BoundsInt bound = groundTileMap.cellBounds;
        TileBase[] tiles = groundTileMap.GetTilesBlock(bound);
        foreach(TileBase tile in tiles)
        {
            if (tile != null && !dict.ContainsKey(tile.name))
            {
                dict[tile.name] = tile;
            }
        }

        if(seasonTileSet != null)
        {
            foreach (SeasonTileSet.Entry entry in seasonTileSet.entries)
            {
                if (entry.spring != null && !dict.ContainsKey(entry.spring.name)) dict[entry.spring.name] = entry.spring;
                if (entry.summer != null && !dict.ContainsKey(entry.summer.name)) dict[entry.summer.name] = entry.summer;
                if (entry.autumn != null && !dict.ContainsKey(entry.autumn.name)) dict[entry.autumn.name] = entry.autumn;
                if (entry.winter != null && !dict.ContainsKey(entry.winter.name)) dict[entry.winter.name] = entry.winter;
            }
        }
    }

    public TileBase GetTile(string name)
    {
        if(!string.IsNullOrEmpty(name) && dict.TryGetValue(name, out TileBase tile) && tile != null)
        {
            return tile;
        }
        return null;
    }

    public bool ApplyFertilizer(Vector3Int cellPos, FertilizerType fertilizerType)
    {
        FarmCell cell = currentFarmData.GetCell(cellPos);
        if(cell == null)
        {
            cell = currentFarmData.SetCell(cellPos);
        }
        if(cell.state == FarmCellState.Tilled && cell.fertilizer == FertilizerType.None)
        {
            cell.fertilizer = fertilizerType;
            TileBase tile = GetFertilizeTile(fertilizerType);
            fertilizerTileMap.SetTile(cellPos, tile);
            return true;
        }
        return false;
    }

    private TileBase GetFertilizeTile(FertilizerType type) => type switch
    {
        FertilizerType.SpeedGro or FertilizerType.DeluxeSpeedGro or FertilizerType.HyperSpeedGro => speedGroTile,
        FertilizerType.BasicFertilizer or FertilizerType.QualityFertilizer or FertilizerType.DeluxeFertilizer => qualityFertilizer,
        FertilizerType.BasicRetainingSoil or FertilizerType.QualityRetainingSoil or FertilizerType.DeluxeRetainingSoil => retainingSoilTile,
        _ => null
    };

    public void HandleNewDay()
    {
        // [MP-HOOK] Only the Server runs daily crop growth and soil updates in multiplayer.
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked && !NetworkManager.Singleton.IsServer) return;

        foreach(FarmCell cell in currentFarmData.cells)
        {
            if(cell.state == FarmCellState.Tilled && string.IsNullOrEmpty(cell.cropId))
            {
                cell.untillDays++;
                if(cell.untillDays >= maxunTillDays)
                {
                    ClearSoil(cell.position);
                    continue;
                }
            }
            else
            {
                cell.untillDays = 0;
            }
            if (cell.isWithered)
            {
                groundTileMap.SetTile(cell.position, soilTile);
                fertilizerTileMap.SetTile(cell.position, null);
                cell.fertilizer = FertilizerType.None;
                cell.wateredToday = false;
                continue;
            }
            if(farmCells.TryGetValue(cell.position, out CropTile croptile) && croptile != null)
            {
                Debug.Log("Trang thai " + cell.state);
                croptile.Check(cell.wateredToday, cell.state);
                if (croptile.isWithered)
                {
                    groundTileMap.SetTile(cell.position, soilTile);
                    fertilizerTileMap.SetTile(cell.position, null);
                    cell.fertilizer = FertilizerType.None;
                    cell.isWithered = croptile.isWithered;
                    cell.wateredToday = false;
                    continue;
                }
                croptile.Grow(cell.wateredToday, cell.fertilizer);
                cell.growthDays = croptile.currentGrowthStage;
                if (croptile.isHavest)
                {
                    cell.state = FarmCellState.ReadyToHarvest;
                }
                else if (cell.growthDays > 0)
                {
                    cell.state = FarmCellState.Growing;
                }
            }

            if (cell.wateredToday)
            {
                bool retainWater = FertilizerManager.ShouldRetainWater(cell.fertilizer);
                if (!retainWater)
                {
                    groundTileMap.SetTile(cell.position, soilTile);
                    cell.wateredToday = false;
                }
            }
        }

        // [MP-HOOK] Replicate updated daily soil/crop state to all clients.
        if (isNetworked && NetworkManager.Singleton.IsServer)
        {
            SoilManagerNetworkBridge.Instance?.SyncAllFromSoilManager();
        }
    }

    public void ClearCropTile(Vector3Int pos)
    {
        if(farmCells.TryGetValue(pos, out CropTile cropTile) && cropTile != null)
        {
            farmCells.Remove(pos);
            Destroy(cropTile.gameObject);
        }
        FarmCell cell = currentFarmData.GetCell(pos);
        if(cell != null)
        {
            cell.cropId = null;
            cell.isWithered = false;
            cell.state = FarmCellState.Tilled;
        }
    }

    public void ClearSoil(Vector3Int pos)
    {
        FarmCell cell = currentFarmData.GetCell(pos);
        if (cell == null || cell.state == FarmCellState.Empty) return;
        ClearCropTile(pos);
        RestoreGround(pos, cell.originTile != null ? cell.originTile : GetTile(cell.originTileName));
        cell.state = FarmCellState.Empty;
        cell.fertilizer = FertilizerType.None;
        cell.originTile = null;
        cell.originTileName = null;
        cell.wateredToday = false;
        cell.untillDays = 0;
    }

    public void ReBuildFarm()
    {
        // [MP-HOOK] A spawned peer rebuilds from the host snapshot.
        var bridge = SoilManagerNetworkBridge.Instance;
        if (bridge != null && bridge.IsSpawned && !bridge.IsServer)
        {
            bridge.HydrateAllFromNetworkList();
            return;
        }

        foreach (var entry in groundBeforeSoil)
        {
            groundTileMap.SetTile(entry.Key, InCurrentSeason(entry.Value));
            fertilizerTileMap?.SetTile(entry.Key, null);
        }
        groundBeforeSoil.Clear();
        ClearFarm();
        foreach(FarmCell cell in currentFarmData.cells)
        {
            if (cell.state == FarmCellState.Empty) continue;
            PaintSoil(cell.position, cell.wateredToday ? soilWetTile : soilTile);
            fertilizerTileMap?.SetTile(cell.position, GetFertilizeTile(cell.fertilizer));

            if (!string.IsNullOrEmpty(cell.cropId))
            {
                CropData cropData = GetCropData(cell.cropId);
                Vector3 position = groundTileMap.GetCellCenterWorld(cell.position);
                CropTile cropTile = Instantiate(cropTilePrefab, position, Quaternion.identity, transform);
                cropTile.Init(cropData, cell.growthDays, cell.isWithered);
                farmCells[cell.position] = cropTile;
            }
        }
        // [MP-HOOK] Publish the loaded host farm even if the bridge spawned before LoadGame.
        bridge?.SyncAllFromSoilManager();
    }

    private void PaintSoil(Vector3Int pos, TileBase tile)
    {
        groundBeforeSoil.TryAdd(pos, groundTileMap.GetTile(pos));
        groundTileMap.SetTile(pos, tile);
    }

    private TileBase InCurrentSeason(TileBase tile)
    {
        return tile != null && seasonTileSet != null && TimeManager.Instance != null
            ? seasonTileSet.GetSeasonTile(tile, TimeManager.Instance.currentSeason)
            : tile;
    }

    private void RestoreGround(Vector3Int pos, TileBase origin)
    {
        bool hadSoil = groundBeforeSoil.Remove(pos, out TileBase previousGround);
        if (origin != null || hadSoil)
        {
            groundTileMap.SetTile(pos, InCurrentSeason(origin != null ? origin : previousGround));
        }
        fertilizerTileMap?.SetTile(pos, null);
    }

    private void ClearFarm()
    {
        foreach(CropTile crop in farmCells.Values)
        {
            if (crop != null)
            {
                Destroy(crop.gameObject);
            }
        }
        farmCells.Clear();
    }

    public void ReBuildTree()
    {
        RegisterTree();
        foreach (TreeCell cell in currentFarmData.treeCells)
        {
            if(treeCells.TryGetValue(cell.position, out Tree tree) && tree != null)
            {
                tree.Init(cell.currentDamage, cell.isFelled);
                if(cell.isFelled)
                {
                    treeCells.Remove(cell.position);
                }
            }
        }
    }

    public void RegisterTree()
    {
        treeCells.Clear();
        Tree[] trees = UnityEngine.Object.FindObjectsByType<Tree>();
        foreach(Tree t in trees)
        {
            Vector3Int pos = groundTileMap.WorldToCell(t.transform.position);
            treeCells[pos] = t;
        }
    }

    public void ReBuildRock()
    {
        RegisterRock();
        foreach (RockCell cell in currentFarmData.rockCells)
        {
            if (rockCells.TryGetValue(cell.position, out Rock rock) && rock != null)
            {
                if (cell.isDestroyed)
                {
                    rock.Init(true);
                    rockCells.Remove(cell.position);
                }
            }
        }
    }

    private void RegisterRock()
    {
        rockCells.Clear();
        Rock[] rocks = UnityEngine.Object.FindObjectsByType<Rock>();
        foreach (Rock r in rocks)
        {
            Vector3Int pos = groundTileMap.WorldToCell(r.transform.position);
            rockCells[pos] = r;
        }
    }

    public CropData GetCropData(string cropId)
    {
        foreach(CropData cropData in cropDataList)
        {
            if (cropData != null && cropData.id == cropId)
            {
                return cropData;
            }
        }
        return null;
    }

    // [MP-HOOK] Server-side helper to instantiate and plant a CropTile cleanly.
    public bool SpawnAndPlantCrop(Vector3Int pos, CropData cropData)
    {
        if (cropData == null || cropTilePrefab == null || groundTileMap == null) return false;
        if (!IsTilled(pos)) return false;

        Vector3 worldCenter = groundTileMap.GetCellCenterWorld(pos);
        worldCenter.z = 0f;
        CropTile cropTile = Instantiate(cropTilePrefab, worldCenter, Quaternion.identity, transform);
        cropTile.Init(cropData);
        PlantCrop(pos, cropData, cropTile);
        return true;
    }

    // [MP-HOOK] Client-side helper to apply replicated NetworkSoilTileData to local SoilManager & Tilemaps.
    public void RemoveNetworkTileState(Vector3Int pos, string originTileName = null)
    {
        if (currentFarmData == null || groundTileMap == null) return;
        FarmCell cell = currentFarmData.GetCell(pos);
        RestoreGround(pos, GetTile(originTileName) ?? cell?.originTile ?? GetTile(cell?.originTileName));
        ClearCropTile(pos);
        if (cell != null) currentFarmData.cells.Remove(cell);
    }

    public void ApplyNetworkTileState(NetworkSoilTileData netData)
    {
        if (currentFarmData == null || groundTileMap == null) return;

        Vector3Int pos = netData.Position;
        if (netData.State == FarmCellState.Empty)
        {
            RemoveNetworkTileState(pos, netData.originTileName.ToString());
            return;
        }
        FarmCell cell = currentFarmData.GetCell(pos);
        if (cell == null)
        {
            cell = currentFarmData.SetCell(pos);
        }

        cell.state = netData.State;
        cell.wateredToday = netData.wateredToday;
        cell.growthDays = netData.growthDays;
        cell.daysToMature = netData.daysToMature;
        cell.cropId = netData.cropId.IsEmpty ? null : netData.cropId.ToString();
        cell.isWithered = netData.isWithered;
        cell.fertilizer = netData.Fertilizer;
        cell.originTileName = netData.originTileName.IsEmpty ? null : netData.originTileName.ToString();

        cell.originTile = GetTile(cell.originTileName);
        PaintSoil(pos, cell.wateredToday ? soilWetTile : soilTile);
        fertilizerTileMap?.SetTile(pos, GetFertilizeTile(cell.fertilizer));

        if (string.IsNullOrEmpty(cell.cropId))
        {
            if (farmCells.TryGetValue(pos, out CropTile existingCrop) && existingCrop != null)
            {
                Destroy(existingCrop.gameObject);
            }
            farmCells.Remove(pos);
        }
        else
        {
            CropData cropData = GetCropData(cell.cropId);
            if (cropData != null)
            {
                if (!farmCells.TryGetValue(pos, out CropTile cropTile) || cropTile == null)
                {
                    if (cropTilePrefab != null)
                    {
                        Vector3 worldCenter = groundTileMap.GetCellCenterWorld(pos);
                        worldCenter.z = 0f;
                        cropTile = Instantiate(cropTilePrefab, worldCenter, Quaternion.identity, transform);
                        farmCells[pos] = cropTile;
                    }
                }
                if (cropTile != null)
                {
                    cropTile.Init(cropData, cell.growthDays, cell.isWithered);
                }
            }
        }
    }

// #if UNITY_EDITOR
//     [ContextMenu("Get CropData")]
//     public void GetAllCropData()
//     {
//         cropDataList.Clear();
//         string[] guids = UnityEditor.AssetDatabase.FindAssets("t:CropData");
//         foreach (string guid in guids)
//         {
//             string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
//             CropData data = UnityEditor.AssetDatabase.LoadAssetAtPath<CropData>(path);
//             if (data != null)
//             {
//                 cropDataList.Add(data);
//             }
//         }
//         cropDataList.Sort((a, b) => string.Compare(a.id, b.id, StringComparison.Ordinal));
//         UnityEditor.EditorUtility.SetDirty(this);
//     }
// #endif

}
