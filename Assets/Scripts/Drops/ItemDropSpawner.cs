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
        // [MP-HOOK] Play Solo loads Mine as a Single scene and uses its local WorldItem prefab.
        if (!localAreaScene.IsValid() && NetworkSessionService.Instance != null && NetworkSessionService.Instance.IsSolo)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.name == "Mine") localAreaScene = activeScene;
        }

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
            if (worldItemInstance.gameObject.scene != localAreaScene)
            {
                SceneManager.MoveGameObjectToScene(worldItemInstance.gameObject, localAreaScene);
            }
            return worldItemInstance;
        }

        // [MP-HOOK] Spawn as networked object if in multiplayer session
        if (!TrySpawnNetworked(worldItemInstance, item, amount, quality, landingPos))
        {
            if (worldItemInstance != null)
            {
                Destroy(worldItemInstance.gameObject);
            }
            return null;
        }

        return worldItemInstance;
    }

    /// <summary>
    /// Spawns an overflow/reward drop near the local player. On a non-server client outside local areas,
    /// routes the request to the server via PlayerNetworkAvatar so both Host and Client see and can pick it up.
    /// </summary>
    public bool TrySpawnLocalPlayerDrop(
        ItemData item,
        int amount,
        Vector3 origin,
        CropQuality quality = CropQuality.Normal,
        System.Action<bool> onCompleted = null,
        int transactionId = 0,
        byte transactionKind = 0)
    {
        if (item == null || amount <= 0)
        {
            onCompleted?.Invoke(false);
            return false;
        }

        Scene localAreaScene = LocalAreaTransition.GetLocalAreaSceneAt(origin);
        bool isLocalAreaDrop = localAreaScene.IsValid();
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

        if (isLocalAreaDrop || !isNetworked || NetworkManager.Singleton.IsServer)
        {
            bool ok = SpawnDrop(item, amount, origin, quality) != null;
            onCompleted?.Invoke(ok);
            return ok;
        }

        PlayerNetworkAvatar localAvatar = PlayerNetworkAvatar.LocalInstance;
        if (localAvatar == null || !localAvatar.IsSpawned)
        {
            onCompleted?.Invoke(false);
            return false;
        }

        return localAvatar.RequestSpawnOverflowDrop(
            item,
            amount,
            origin,
            quality,
            onCompleted,
            transactionId,
            transactionKind);
    }

    /// <summary>
    /// Attempts to spawn the WorldItem as a networked object if NetworkManager is listening.
    /// Returns false if networked spawning failed or was invoked on a non-server peer.
    /// </summary>
    private bool TrySpawnNetworked(WorldItem worldItem, ItemData item, int amount, CropQuality quality, Vector3 landingPos)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return true; // Offline/singleplayer - no network spawn needed
        }

        if (worldItem == null) return false;

        // Only server can spawn networked drops
        if (!NetworkManager.Singleton.IsServer) return false;

        var networkObject = worldItem.GetComponent<NetworkObject>();
        if (networkObject == null)
        {
            Debug.LogWarning("[ItemDropSpawner] WorldItem prefab missing NetworkObject - cannot spawn networked.");
            return false;
        }

        if (!NetworkManager.Singleton.NetworkConfig.Prefabs.Contains(worldItemPrefab.gameObject))
        {
            Debug.LogWarning($"[ItemDropSpawner] '{worldItemPrefab.name}' is not registered in NetworkConfig.Prefabs.");
            return false;
        }

        // Initialize network data before spawning
        var netBehaviour = worldItem.GetComponent<WorldItemNetworkBehaviour>();
        if (netBehaviour != null)
        {
            netBehaviour.InitializeServerData(item, amount, quality, landingPos);
        }

        try
        {
            networkObject.Spawn(true); // true = destroy with scene
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning($"[ItemDropSpawner] Network spawn failed ({exception.GetType().Name}).");
            return false;
        }

        return networkObject.IsSpawned;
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
