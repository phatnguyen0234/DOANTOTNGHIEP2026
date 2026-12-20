using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

// Quản lý việc khởi tạo và phân tán các vật phẩm rơi (WorldItem) trong game.
// Đảm bảo không đối tượng nào (Tree, Crop, Rock...) phải tự Instantiate vật phẩm trực tiếp.
public class ItemDropSpawner : MonoBehaviour
{
    public static ItemDropSpawner Instance { get; private set; }

    [Header("Prefab & Spawning Settings")]
    [Tooltip("Prefab chuẩn đại diện cho WorldItem trên mặt đất (must have NetworkObject + WorldItemNetworkBehaviour for multiplayer).")]
    [SerializeField] private WorldItem worldItemPrefab;

    [Tooltip("Bán kính phân tán ngẫu nhiên mặc định xung quanh điểm rơi.")]
    [SerializeField] private float defaultSpreadRadius = 0.8f;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        ResolvePrefab();
    }

    private void ResolvePrefab()
    {
        if (worldItemPrefab == null)
        {
#if UNITY_EDITOR
            // [MP-HOOK] Prefer WorldItem_Network prefab when available for multiplayer drop spawning.
            string[] netGuids = UnityEditor.AssetDatabase.FindAssets("WorldItem_Network t:Prefab");
            if (netGuids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(netGuids[0]);
                worldItemPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<WorldItem>(path);
                if (worldItemPrefab != null) return;
            }

            string[] guids = UnityEditor.AssetDatabase.FindAssets("WorldItem t:Prefab");
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                worldItemPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<WorldItem>(path);
            }
#endif
        }
    }

#if UNITY_EDITOR
    private void Reset()
    {
        ResolvePrefab();
    }
#endif

    // 1. Hàm gốc (dành cho code cũ hoặc DropTable khi rơi đồ không có phẩm chất)
    public WorldItem SpawnDrop(ItemData item, int amount, Vector3 origin, float spreadRadius = -1f)
    {
        return SpawnDrop(item, amount, origin, CropQuality.Normal, spreadRadius);
    }

    // 2. Hàm mở rộng (dành riêng khi muốn truyền CropQuality như thu hoạch nông sản)
    public WorldItem SpawnDrop(ItemData item, int amount, Vector3 origin, CropQuality quality, float spreadRadius = -1f)
    {
        if (item == null || amount <= 0)
            return null;

        // [MP-HOOK] BF-13: drops inside a local area (house / store / mine loaded on this machine only) stay local, on every machine.
        Scene localAreaScene = LocalAreaTransition.GetLocalAreaSceneAt(origin);
        bool isLocalAreaDrop = localAreaScene.IsValid();

        // [MP-HOOK] In multiplayer, only the Server may spawn drops.
        if (!isLocalAreaDrop && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsServer)
        {
            return null;
        }

        if (spreadRadius < 0f)
        {
            spreadRadius = defaultSpreadRadius;
        }

        Vector3 spawnOrigin = new Vector3(origin.x, origin.y, 0f);
        Vector2 randomOffset = Random.insideUnitCircle * spreadRadius;
        Vector3 landingPos = spawnOrigin + new Vector3(randomOffset.x, randomOffset.y, 0f);

        WorldItem worldItemInstance = CreateWorldItemInstance(spawnOrigin);
        if (worldItemInstance == null) return null;
        worldItemInstance.Initialize(item, amount, landingPos, quality);

        if (isLocalAreaDrop)
        {
            // Unspawned copy: ItemCollector picks it up locally, and it is unloaded together with the area.
            SceneManager.MoveGameObjectToScene(worldItemInstance.gameObject, localAreaScene);
            return worldItemInstance;
        }

        // [MP-HOOK] Spawn as networked object if in multiplayer session
        TrySpawnNetworked(worldItemInstance, item, amount, quality, landingPos);

        return worldItemInstance;
    }

    /// <summary>
    /// Attempts to spawn the WorldItem as a networked object if NetworkManager is listening.
    /// Falls back gracefully if the prefab doesn't have NetworkObject or if not in multiplayer.
    /// </summary>
    private void TrySpawnNetworked(WorldItem worldItem, ItemData item, int amount, CropQuality quality, Vector3 landingPos)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return; // Offline/singleplayer - no network spawn needed
        }

        if (worldItem == null) return;

        var networkObject = worldItem.GetComponent<NetworkObject>();
        if (networkObject == null)
        {
            Debug.LogWarning("[ItemDropSpawner] WorldItem prefab missing NetworkObject - cannot spawn networked. Falling back to local-only.");
            return;
        }

        // Only server can spawn
        if (!NetworkManager.Singleton.IsServer) return;

        // Initialize network data before spawning
        var netBehaviour = worldItem.GetComponent<WorldItemNetworkBehaviour>();
        if (netBehaviour != null)
        {
            netBehaviour.InitializeServerData(item, amount, quality, landingPos);
        }

        networkObject.Spawn(true); // true = destroy with scene
    }

    public bool TrySpawnChestSpill(IReadOnlyList<NetworkInventorySlotData> stacks, Vector3 position)
    {
        if (worldItemPrefab == null || ItemDatabase.Instance == null) return false;
        var manager = NetworkManager.Singleton;
        bool networked = manager != null && manager.IsListening;
        if (networked && (!manager.IsServer || !worldItemPrefab.TryGetComponent<NetworkObject>(out _) ||
            !worldItemPrefab.TryGetComponent<WorldItemNetworkBehaviour>(out _) ||
            !manager.NetworkConfig.Prefabs.Contains(worldItemPrefab.gameObject))) return false;

        var items = new ItemData[stacks.Count];
        for (int i = 0; i < stacks.Count; i++)
        {
            if (stacks[i].IsEmpty) return false;
            items[i] = ItemDatabase.Instance.GetItemById(stacks[i].itemId.ToString());
            if (items[i] == null) return false;
        }

        position.z = 0f;
        var created = new List<WorldItem>(stacks.Count);
        try
        {
            // The batch completes in one server callback, before any toss or pickup can finish.
            for (int i = 0; i < stacks.Count; i++)
            {
                WorldItem drop = CreateWorldItemInstance(position);
                if (drop == null) throw new System.InvalidOperationException("Could not create chest spill drop.");
                created.Add(drop);
                var quality = (CropQuality)stacks[i].quality;
                drop.Initialize(items[i], stacks[i].count, position, quality);
                if (!networked) continue;
                TrySpawnNetworked(drop, items[i], stacks[i].count, quality, position);
                if (!drop.GetComponent<NetworkObject>().IsSpawned)
                    throw new System.InvalidOperationException("Could not spawn chest spill drop on the network.");
            }
            return true;
        }
        catch (System.Exception exception)
        {
            foreach (WorldItem drop in created)
            {
                if (drop == null) continue;
                if (drop.TryGetComponent<NetworkObject>(out var obj) && obj.IsSpawned) obj.Despawn(true);
                else Destroy(drop.gameObject);
            }
            Debug.LogWarning($"[ItemDropSpawner] Chest spill canceled ({exception.GetType().Name}).");
            return false;
        }
    }


    // Sinh danh sách nhiều loại vật phẩm rơi từ bảng kết quả DropGenerator
    public void SpawnDrops(IEnumerable<ItemDropResult> drops, Vector3 origin, float spreadRadius = -1f)
    {
        if (drops == null) return;

        if (spreadRadius < 0f)
        {
            spreadRadius = defaultSpreadRadius;
        }

        foreach (ItemDropResult drop in drops)
        {
            if (drop.item != null && drop.amount > 0)
            {
                SpawnDrop(drop.item, drop.amount, origin, spreadRadius);
            }
        }
    }

    // Tiện ích sinh vật phẩm trực tiếp từ một DropTable và DropContext
    public void SpawnFromTable(DropTable table, Vector3 origin, DropContext context = default)
    {
        if (table == null) return;

        List<ItemDropResult> drops = DropGenerator.Generate(table, context);
        SpawnDrops(drops, origin);
    }

    // Khởi tạo instance từ prefab hoặc fallback runtime an toàn nếu prefab chưa được gán
    private WorldItem CreateWorldItemInstance(Vector3 spawnPosition)
    {
        if (worldItemPrefab != null)
        {
            return Instantiate(worldItemPrefab, spawnPosition, Quaternion.identity);
        }

        Debug.LogError("[ItemDropSpawner] WorldItem prefab is not assigned; cannot spawn a drop.");
        return null;
    }
}
