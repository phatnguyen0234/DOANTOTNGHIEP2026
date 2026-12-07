using System;
using UnityEngine;
using UnityEngine.EventSystems;

// Xử lý thao tác công cụ & chiến đấu trong Scene Mine.unity (tách biệt hoàn toàn với FarmInputController & SoilManager).
// Phase 2: Đập đá & quặng trên Layer 7 (Rock) bằng Pickaxe.
// Phase 4: Chiến đấu bằng Kiếm (ToolType.Sword / IsWeapon) hoặc tự vệ bằng Pickaxe khi không đập đá.
public class MineActionController : MonoBehaviour
{
    [Header("Dependencies")]
    [SerializeField] private HotbarController hotbarController;
    [SerializeField] private PlayerCombatController combatController;
    [SerializeField] private Camera mainCamera;

    [Header("Mining Settings")]
    [Tooltip("Layer của đá và quặng (mặc định Layer 7: Rock).")]
    [SerializeField] private LayerMask rockLayerMask;

    [Tooltip("Tầm với tối đa tính từ tâm Player tới tâm khối đá (1.85 bao phủ cả 8 ô xung quanh).")]
    [SerializeField, Min(0.5f)] private float maxMineRange = 1.85f;

    [Tooltip("Bán kính hỗ trợ bắt trúng đá khi click hơi lệch mép collider.")]
    [SerializeField, Min(0.05f)] private float clickSnapRadius = 0.35f;

    private void Awake()
    {
        if (rockLayerMask.value == 0)
        {
            int rockLayer = LayerMask.NameToLayer("Rock");
            rockLayerMask = rockLayer >= 0 ? (1 << rockLayer) : ~0;
        }
    }

    private void Start()
    {
        ResolveDependencies();
    }

    private void Update()
    {
        if (!Input.GetMouseButtonDown(0)) return;
        if (IsBlockedByUIOrState()) return;

        ResolveDependencies();

        ItemData equipped = GetEquippedItem();
        if (equipped == null) return;

        if (equipped.ToolType == ToolType.Sword || equipped.IsWeapon)
        {
            TryAttackWithWeapon(equipped);
        }
        else if (equipped.ToolType == ToolType.Pickaxe)
        {
            if (!TryMineRockAtMouse(equipped))
            {
                TrySelfDefenseWithPickaxe(equipped);
            }
        }
    }

    private bool IsBlockedByUIOrState()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return true;
        }

        if (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.HasActiveScreens)
        {
            return true;
        }

        if (Inventory.Instance != null && Inventory.Instance.IsBagOpen)
        {
            return true;
        }

        if (MineSystem.Instance != null && MineSystem.Instance.IsTransitioning)
        {
            return true;
        }

        PlayerMovement player = PlayerMovement.instance;
        if (player == null || player.IsMovementLocked || player.isSleeping || player.isUsingPickaxe || player.isUsingSword)
        {
            return true;
        }

        if (PlayerHealth.Instance != null && PlayerHealth.Instance.IsKnockedOut)
        {
            return true;
        }

        return false;
    }

    private bool TryMineRockAtMouse(ItemData pickaxeItem)
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (mainCamera == null) return false;

        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return false;

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;

        Rock targetRock = FindRockAtPoint(mouseWorld);
        if (targetRock == null || targetRock.IsBroken) return false;

        Vector3 playerPos = player.transform.position;
        float distance = Vector2.Distance(playerPos, targetRock.transform.position);
        if (distance > maxMineRange) return false;

        Vector2 direction = ((Vector2)(targetRock.transform.position - playerPos)).normalized;
        if (direction == Vector2.zero) direction = player.FacingDirection;

        int toolLevel = ResolveToolLevel(pickaxeItem);

        // UsingPickaxe sẽ chạy animation Pickaxe_*, spawn StoneEffect và trừ 4 Stamina ở OnCompletePickaxe()
        player.UsingPickaxe(direction, targetRock.transform.position);
        targetRock.Hit(player.gameObject, pickaxeItem, toolLevel, damage: 1);
        return true;
    }

    private void TryAttackWithWeapon(ItemData weaponItem)
    {
        if (combatController == null) return;
        if (mainCamera == null) mainCamera = Camera.main;
        if (mainCamera == null) return;

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;

        combatController.TryMeleeAttack(weaponItem, mouseWorld);
    }

    private void TrySelfDefenseWithPickaxe(ItemData pickaxeItem)
    {
        if (combatController == null) return;
        if (mainCamera == null) mainCamera = Camera.main;
        if (mainCamera == null) return;

        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorld.z = 0f;

        Vector2 dir = ((Vector2)(mouseWorld - player.transform.position)).normalized;
        if (dir == Vector2.zero) dir = player.FacingDirection;

        if (combatController.HasEnemyNearPoint(mouseWorld, 0.85f) ||
            combatController.HasEnemyInMeleeRange(player.transform.position, dir, pickaxeItem))
        {
            combatController.TryMeleeAttack(pickaxeItem, mouseWorld);
        }
    }

    private Rock FindRockAtPoint(Vector3 worldPoint)
    {
        Collider2D directHit = Physics2D.OverlapPoint(worldPoint, rockLayerMask);
        if (directHit != null && directHit.TryGetComponent<Rock>(out Rock directRock) && !directRock.IsBroken)
        {
            return directRock;
        }

        Collider2D[] nearHits = Physics2D.OverlapCircleAll(worldPoint, clickSnapRadius, rockLayerMask);
        Rock closest = null;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < nearHits.Length; i++)
        {
            if (nearHits[i] == null) continue;
            if (!nearHits[i].TryGetComponent<Rock>(out Rock rock) || rock.IsBroken) continue;

            float distSq = ((Vector2)(rock.transform.position - worldPoint)).sqrMagnitude;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                closest = rock;
            }
        }

        return closest;
    }

    private ItemData GetEquippedItem()
    {
        if (hotbarController == null) return null;
        InventorySlot slot = hotbarController.SelectedSlot;
        if (slot == null || slot.IsEmpty()) return null;
        return slot.ItemData;
    }

    private void ResolveDependencies()
    {
        if (hotbarController == null)
        {
            hotbarController = FindAnyObjectByType<HotbarController>(FindObjectsInactive.Include);
        }

        if (combatController == null)
        {
            combatController = GetComponent<PlayerCombatController>();
            if (combatController == null)
            {
                combatController = FindAnyObjectByType<PlayerCombatController>(FindObjectsInactive.Include);
            }
            if (combatController == null)
            {
                combatController = gameObject.AddComponent<PlayerCombatController>();
            }
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }
    }

    // Suy luận cấp công cụ từ tên/ID ItemData sẵn có mà không cần thay đổi cấu trúc ItemData.cs
    private static int ResolveToolLevel(ItemData tool)
    {
        if (tool == null) return 1;

        string key = $"{tool.ItemID} {tool.ItemName}".ToLowerInvariant();
        if (key.Contains("obsidian") || key.Contains("shadow") || key.Contains("crimson") || key.Contains("fairy") || key.Contains("frost") || key.Contains("platinum"))
        {
            return 4;
        }
        if (key.Contains("gold") || key.Contains("iron"))
        {
            return 3;
        }
        if (key.Contains("copper"))
        {
            return 2;
        }
        return 1;
    }
}
