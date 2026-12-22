using System;
using System.Collections.Generic;
using UnityEngine;
// [MP-HOOK] Netcode ownership check for local item collection
using Unity.Netcode;

// Thành phần gắn trên Player chịu trách nhiệm hút (Magnet) và thu gom (Collect) vật phẩm vào Inventory.
// Phân tách 2 vùng bán kính: Magnet Radius (hút từ xa) và Pickup Radius (thu nhặt khi tới gần).
// Hỗ trợ xử lý thông minh khi túi đồ đầy: dừng hút, giữ lại phần dư trên mặt đất và phát sự kiện OnInventoryFull.
public class ItemCollector : MonoBehaviour
{
    [Header("Inventory & Stats Reference")]
    [Tooltip("Tham chiếu tới Inventory của người chơi (tự động tìm kiếm nếu để trống).")]
    [SerializeField] private Inventory inventory;
    [SerializeField] private CharacterStats characterStats;

    [Header("Range & Detection Settings")]
    [Tooltip("Bán kính hút vật phẩm từ xa về phía người chơi.")]
    [SerializeField, Min(0.1f)] private float magnetRadius = 2.0f;

    [Tooltip("Bán kính tiếp xúc để nhặt vật phẩm vào túi đồ.")]
    [SerializeField, Min(0.1f)] private float pickupRadius = 0.5f;

    [Tooltip("LayerMask quét vật phẩm rơi để tối ưu hiệu năng (Mặc định: Tất cả).")]
    [SerializeField] private LayerMask itemLayerMask = ~0;

    [Tooltip("Khoảng thời gian tối thiểu giữa 2 lần phát thông báo túi đồ đầy (giây).")]
    [SerializeField, Min(0.2f)] private float fullNotificationCooldown = 2f;

    [Header("Audio & Effects (Optional)")]
    [SerializeField] private AudioClip pickupSound;
    [SerializeField] private AudioSource audioSource;

    public event Action<ItemData, int> OnInventoryFull;

    // Danh sách tự giãn: mảng cố định cũ (20) bị tràn ở khu nhiều collider (đá, cây, quái...) làm bỏ sót vật phẩm rơi
    private readonly List<Collider2D> hitBuffer = new List<Collider2D>(64);
    private float nextFullNotifyTime = 0f;
    private float effectiveMagnetRadius;

    public float EffectiveMagnetRadius => effectiveMagnetRadius > 0f ? effectiveMagnetRadius : magnetRadius;

    private void Awake()
    {
        ResolveInventory();
        ResolveCharacterStats();
        RefreshMagnetRadius();
    }

    private void OnEnable()
    {
        ResolveCharacterStats();
        SubscribeStats();
        RefreshMagnetRadius();
    }

    private void OnDisable()
    {
        UnsubscribeStats();
    }

    private void Start()
    {
        ResolveInventory();
        ResolveCharacterStats();
        RefreshMagnetRadius();
    }

    // [MP-HOOK] Bind the owner's stat source when it becomes available on the farm.
    internal void BindFoodCharacterStats(CharacterStats stats)
    {
        UnsubscribeStats();
        characterStats = stats;
        if (isActiveAndEnabled) SubscribeStats();
        RefreshMagnetRadius();
    }

    private void ResolveCharacterStats()
    {
        if (characterStats == null) characterStats = GetComponent<CharacterStats>();
        if (characterStats == null) characterStats = GetComponentInParent<CharacterStats>();
        if (characterStats == null) characterStats = CharacterStats.Instance;
    }

    private void SubscribeStats()
    {
        if (characterStats != null)
        {
            characterStats.OnStatChanged -= HandleStatChanged;
            characterStats.OnStatChanged += HandleStatChanged;
        }
    }

    private void UnsubscribeStats()
    {
        if (characterStats != null)
        {
            characterStats.OnStatChanged -= HandleStatChanged;
        }
    }

    private void HandleStatChanged(StatType statType, float oldValue, float newValue)
    {
        if (statType == StatType.PickupRadius)
        {
            RefreshMagnetRadius();
        }
    }

    private void RefreshMagnetRadius()
    {
        effectiveMagnetRadius = characterStats != null
            ? Mathf.Max(0.5f, characterStats.GetValue(StatType.PickupRadius))
            : magnetRadius;
    }

    private void Update()
    {
        // [MP-HOOK] Only local owner (or offline singleplayer) scans and attracts items
        if (!CanCollectLocally()) return;
        ScanAndAttractItems();
    }

    // [MP-HOOK] Guards against remote avatars triggering local Inventory.AddItem
    private bool CanCollectLocally()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening)
        {
            return true;
        }
        var avatar = GetComponentInParent<PlayerNetworkAvatar>();
        return avatar != null && avatar.IsOwner;
    }

    private void ResolveInventory()
    {
        // [MP-HOOK] Prefer the owner-bound InventoryNetworkBridge whenever a session is active.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            Inventory localInventory = PlayerNetworkAvatar.GetLocalPlayerInventory();
            inventory = localInventory != null && localInventory.isActiveAndEnabled && localInventory.IsPlayerInventory
                ? localInventory
                : null;
            return;
        }

        if (inventory == null)
        {
            inventory = Inventory.Instance;
        }

        if (inventory == null)
        {
            inventory = GetComponent<Inventory>();
        }

        if (inventory == null)
        {
            inventory = GetComponentInParent<Inventory>();
        }

        if (inventory == null)
        {
            inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
        }
    }

    private bool CanCollectAny(ItemData item)
    {
        if (item == null) return false;
        if (inventory == null) ResolveInventory();
        if (inventory == null) return false;
        return inventory.CanAddItem(item, 1);
    }

    // Quét các vật phẩm trong tầm Magnet và Pickup
    private void ScanAndAttractItems()
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(itemLayerMask);
        filter.useTriggers = Physics2D.queriesHitTriggers;
        int hitCount = Physics2D.OverlapCircle(transform.position, EffectiveMagnetRadius, filter, hitBuffer);

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D col = hitBuffer[i];
            if (col == null) continue;

            if (col.TryGetComponent<WorldItem>(out WorldItem worldItem))
            {
                if (!worldItem.CanPickup) continue;

                float distance = Vector2.Distance(transform.position, worldItem.transform.position);

                if (!CanCollectAny(worldItem.Item))
                {
                    worldItem.StopAttract();
                    if (distance <= pickupRadius)
                    {
                        NotifyInventoryFull(worldItem.Item, worldItem.Amount);
                    }
                    continue;
                }

                if (distance <= pickupRadius)
                {
                    Collect(worldItem);
                }
                else
                {
                    worldItem.AttractTo(transform);
                }
            }
        }
    }

    // Xử lý logic nhặt vật phẩm vào Inventory
    public void Collect(WorldItem worldItem)
    {
        // [MP-HOOK] Prevent remote player avatars from collecting into local Inventory
        if (!CanCollectLocally()) return;
        if (worldItem == null || !worldItem.CanPickup) return;

        // [MP-HOOK] If networked, delegate to WorldItemNetworkBehaviour for server-authoritative pickup
        var netBehaviour = worldItem.GetComponent<WorldItemNetworkBehaviour>();
        if (netBehaviour != null && netBehaviour.IsSpawned)
        {
            netBehaviour.RequestPickup();
            return;
        }

        // Singleplayer / offline fallback
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (isNetworked)
        {
            ResolveInventory();
        }
        else if (inventory == null)
        {
            ResolveInventory();
        }

        if (inventory == null)
        {
            Debug.LogWarning("[ItemCollector] No active local player Inventory is available for pickup.", this);
            return;
        }

        int originalAmount = worldItem.Amount;
        // Gọi AddItem: trả về số lượng còn dư không thể chứa hết trong kho
        int remaining = inventory.AddItem(worldItem.Item, originalAmount);

        if (remaining <= 0)
        {
            // Nhặt thành công toàn bộ
            worldItem.MarkAsCollected();
            PlayPickupFeedback();
            Destroy(worldItem.gameObject);
        }
        else
        {
            // Kho đồ chỉ còn chỗ cho một phần (hoặc đầy hoàn toàn), giữ phần dư lại trên mặt đất và ngừng hút
            if (remaining < originalAmount)
            {
                PlayPickupFeedback();
            }

            worldItem.SetAmount(remaining);
            worldItem.StopAttract();
            NotifyInventoryFull(worldItem.Item, remaining);
        }
    }

    private void NotifyInventoryFull(ItemData item, int remainingAmount)
    {
        if (Time.time < nextFullNotifyTime) return;
        nextFullNotifyTime = Time.time + fullNotificationCooldown;
        OnInventoryFull?.Invoke(item, remainingAmount);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        // [MP-HOOK] OnTriggerEnter2D fires even when MonoBehaviour is disabled; enforce ownership check
        if (!CanCollectLocally()) return;
        if (other.TryGetComponent<WorldItem>(out WorldItem worldItem))
        {
            if (worldItem.CanPickup)
            {
                Collect(worldItem);
            }
        }
    }

    private void PlayPickupFeedback()
    {
        if (pickupSound != null)
        {
            if (audioSource != null)
            {
                audioSource.PlayOneShot(pickupSound);
            }
            else
            {
                AudioSource.PlayClipAtPoint(pickupSound, transform.position);
            }
        }
        else
        {
            // [SFX-HOOK] Fallback to centralized SFXManager when no per-prefab pickupSound is assigned.
            SFXManager.Instance?.PlayLocal(SFXId.ItemPickup);
        }
    }

    private void OnDrawGizmosSelected()
    {
        // Vùng Magnet (Xanh lục nhạt)
        Gizmos.color = new Color(0f, 1f, 1f, 0.4f);
        Gizmos.DrawWireSphere(transform.position, Application.isPlaying ? EffectiveMagnetRadius : magnetRadius);

        // Vùng Pickup (Xanh lá)
        Gizmos.color = new Color(0f, 1f, 0f, 0.6f);
        Gizmos.DrawWireSphere(transform.position, pickupRadius);
    }
}
