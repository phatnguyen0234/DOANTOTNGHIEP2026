using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Shows which resource the local owner can hit at the pointer.</summary>
[DisallowMultipleComponent]
public sealed class ToolTargetHighlighter : MonoBehaviour
{
    private static readonly int TintProperty = Shader.PropertyToID("_Color");
    private const float FarmServerReach = 7f;

    [Header("Pointer")]
    [Tooltip("Match the action controller's camera. Leave empty to use the active Main Camera.")]
    [SerializeField] private Camera pointerCamera;
    [Tooltip("Match the action controller's hotbar. Falls back to the active hotbar during additive areas.")]
    [SerializeField] private HotbarController hotbar;
    [Tooltip("HDR color multiplier for the existing sprite material.")]
    [ColorUsage(false, true)]
    [SerializeField] private Color highlightTint = new Color(2.4f, 2.0f, 0.75f, 1f);

    [Header("Farm")]
    [Tooltip("Copy the Tool Config Databases from FarmInputController in the same order.")]
    [SerializeField] private ToolConfigDatabase[] farmToolConfigs;
    [Tooltip("Match the Tree Mask on FarmInputController.")]
    [SerializeField] private LayerMask treeMask = 1 << 6;
    [Tooltip("Match the Bush Mask on FarmInputController. Zero falls back to the Bush layer.")]
    [SerializeField] private LayerMask bushMask;

    [Header("Mine")]
    [Tooltip("Match the Rock Layer Mask on MineActionController.")]
    [SerializeField] private LayerMask mineRockMask = 1 << 7;
    [Tooltip("Match the fallback Max Mine Range on MineActionController. MiningToolData overrides it.")]
    [SerializeField, Min(0.5f)] private float maxMineRange = 1.85f;
    [Tooltip("Match Click Snap Radius on MineActionController.")]
    [SerializeField, Min(0.05f)] private float clickSnapRadius = 0.35f;

    private readonly List<Collider2D> pointerHits = new List<Collider2D>(16);
    private readonly List<Collider2D> cellHits = new List<Collider2D>(16);
    private readonly List<Vector3Int> swingCells = new List<Vector3Int>(225);
    private FarmInputController farm;
    private MineActionController mine;
    private HotbarController fallbackHotbar;
    private int rockMask;
    private ItemData lastItem;
    private ToolConfigEntry farmConfig;
    private float mineRange;
    private float mineReadyTime;
    private bool wasMining;
    private SpriteRenderer highlighted;
    private MaterialPropertyBlock originalProperties;
    private MaterialPropertyBlock highlightProperties;

    private void Awake()
    {
        farm = GetComponent<FarmInputController>();
        mine = GetComponent<MineActionController>();
        rockMask = LayerMask.GetMask("Rock");
        if (bushMask.value == 0) bushMask = LayerMask.GetMask("Bush");
        if (mineRockMask.value == 0) mineRockMask = rockMask != 0 ? rockMask : ~0;
        originalProperties = new MaterialPropertyBlock();
        highlightProperties = new MaterialPropertyBlock();
    }

    private void OnEnable() => SceneManager.activeSceneChanged += HandleSceneChange;

    private void OnDisable()
    {
        SceneManager.activeSceneChanged -= HandleSceneChange;
        SetHighlight(null);
    }

    private void HandleSceneChange(Scene previous, Scene next) => SetHighlight(null);

    private void LateUpdate() => SetHighlight(FindTarget());

    private SpriteRenderer FindTarget()
    {
        PlayerMovement player = PlayerMovement.Instance;
        if (player == null || !player.IsSpawned || !player.IsOwner || !GameplayInputGate.IsSessionActive)
        {
            wasMining = false;
            mineReadyTime = 0f;
            return null;
        }

        bool isMine = mine != null && mine.isActiveAndEnabled &&
            (LocalAreaTransition.IsInArea
                ? LocalAreaTransition.IsLocalAreaObject(gameObject)
                : gameObject.scene == SceneManager.GetActiveScene());
        bool isFarm = farm != null && farm.isActiveAndEnabled && !LocalAreaTransition.IsInArea &&
            gameObject.scene == SceneManager.GetActiveScene();
        if (!isMine && !isFarm) return null;

        ItemData item = GetSelectedItem();
        if (isMine) ObserveMineSwing(player, item);
        if (IsBlocked(player)) return null;

        Camera camera = pointerCamera != null ? pointerCamera : Camera.main;
        Vector3 screenPoint = Input.mousePosition;
        if (camera == null || !camera.isActiveAndEnabled || !camera.pixelRect.Contains(screenPoint)) return null;
        Vector3 pointer = camera.ScreenToWorldPoint(screenPoint);
        pointer.z = 0f;

        Component target = isMine ? FindMineRock(player, item, pointer) : FindFarmTarget(player, item, pointer);
        if (target == null) return null;
        SpriteRenderer renderer = target.GetComponent<SpriteRenderer>();
        return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy &&
            renderer.sprite != null ? renderer : null;
    }

    private static bool IsBlocked(PlayerMovement player)
    {
        return !GameplayInputGate.CanRead || Time.timeScale <= 0f || LocalAreaTransition.IsBusy ||
            (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) ||
            (BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.HasActiveScreens) ||
            (Inventory.Instance != null && Inventory.Instance.IsBagOpen) ||
            (MineSystem.Instance != null && MineSystem.Instance.IsTransitioning) ||
            (PlayerHealth.Instance != null && PlayerHealth.Instance.IsKnockedOut) ||
            (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
            (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing) ||
            player.IsMovementLocked || player.isSleeping || player.isCutSceneLoaded ||
            player.isUsingHoe || player.isUsingWater || player.isUsingAxe || player.isUsingPickaxe ||
            player.isUsingSickle || player.isUsingShovel || player.isUsingSword;
    }

    private ItemData GetSelectedItem()
    {
        HotbarController activeHotbar = hotbar;
        if (activeHotbar == null || !activeHotbar.isActiveAndEnabled)
        {
            if (fallbackHotbar == null || !fallbackHotbar.isActiveAndEnabled)
                fallbackHotbar = FindAnyObjectByType<HotbarController>();
            activeHotbar = fallbackHotbar;
        }

        InventorySlot slot = activeHotbar != null ? activeHotbar.SelectedSlot : null;
        return slot != null && !slot.IsEmpty() ? slot.ItemData : null;
    }

    private void ObserveMineSwing(PlayerMovement player, ItemData item)
    {
        // MineActionController starts the cooldown when it starts a pickaxe mining swing.
        if (player.isUsingPickaxe && !wasMining && item != null && item.ToolType == ToolType.Pickaxe)
        {
            float cooldown = MiningStatResolver.Resolve(item, CharacterStats.Instance, maxMineRange).Cooldown;
            mineReadyTime = Time.time + cooldown;
        }
        wasMining = player.isUsingPickaxe;
    }

    private Rock FindMineRock(PlayerMovement player, ItemData item, Vector3 pointer)
    {
        if (item == null || item.ToolType != ToolType.Pickaxe || item.IsWeapon || Time.time < mineReadyTime)
            return null;

        if (item != lastItem)
        {
            lastItem = item;
            mineRange = MiningStatResolver.Resolve(item, CharacterStats.Instance, maxMineRange).Range;
        }

        Collider2D direct = Physics2D.OverlapPoint(pointer, mineRockMask);
        Rock rock = GetMineRock(direct);
        if (rock == null)
        {
            ContactFilter2D filter = CreateFilter(mineRockMask, Physics2D.queriesHitTriggers);
            Physics2D.OverlapCircle(pointer, clickSnapRadius, filter, pointerHits);
            float closestDistance = float.PositiveInfinity;
            foreach (Collider2D hit in pointerHits)
            {
                Rock candidate = GetMineRock(hit);
                if (candidate == null) continue;
                float distance = ((Vector2)(candidate.transform.position - pointer)).sqrMagnitude;
                if (distance >= closestDistance) continue;
                closestDistance = distance;
                rock = candidate;
            }
        }

        return rock != null && rock.gameObject.scene == gameObject.scene &&
            Vector2.Distance(player.transform.position, rock.transform.position) <= mineRange ? rock : null;
    }

    private static Rock GetMineRock(Collider2D hit)
    {
        return hit != null && hit.TryGetComponent(out Rock rock) && !rock.IsBroken ? rock : null;
    }

    private Component FindFarmTarget(PlayerMovement player, ItemData item, Vector3 pointer)
    {
        Tilemap grid = farm.GroundTileMap;
        SoilManager soil = SoilManager.Instance;
        if (item == null || grid == null || soil == null || soil.currentFarmData == null) return null;
        FarmTool tool = farm.CurrentTool;
        if (tool != FarmTool.Axe && tool != FarmTool.Pickaxe && tool != FarmTool.Sickle) return null;

        Vector3 position = player.transform.position;
        Vector3Int origin = grid.WorldToCell(pointer);
        Vector3Int offset = origin - grid.WorldToCell(position);
        // Match the adjacent click cell and the rotated tool footprint used by FarmInputController.
        if (offset == Vector3Int.zero || Mathf.Abs(offset.x) > 1 || Mathf.Abs(offset.y) > 1) return null;

        if (item != lastItem)
        {
            lastItem = item;
            farmConfig = GetFarmConfig(item);
        }
        if (farmConfig == null || farmConfig.IsSingleCenterTile())
        {
            swingCells.Clear();
            swingCells.Add(origin);
        }
        else
        {
            farmConfig.GetTargetCells(origin, pointer - position, swingCells);
        }

        if (tool == FarmTool.Sickle && swingCells.Contains(origin) && soil.IsWithered(origin) &&
            SoilManagerNetworkBridge.Instance != null && SoilManagerNetworkBridge.Instance.IsSpawned &&
            soil.farmCells.TryGetValue(origin, out CropTile crop) && crop != null &&
            crop.gameObject.scene == gameObject.scene)
            return crop;

        int mask = tool == FarmTool.Axe ? treeMask.value : tool == FarmTool.Pickaxe ? rockMask : bushMask.value;
        ContactFilter2D filter = CreateFilter(mask, tool == FarmTool.Sickle && Physics2D.queriesHitTriggers);
        Physics2D.OverlapPoint(pointer, filter, pointerHits);
        foreach (Collider2D hit in pointerHits)
        {
            if (hit.gameObject.scene != gameObject.scene) continue;
            if (tool == FarmTool.Sickle)
            {
                Bush bush = hit.GetComponentInParent<Bush>();
                if (bush != null && !bush.IsCut && IsColliderInSwing(hit, grid, filter)) return bush;
                continue;
            }

            if (WorldResourceNetworkBridge.Instance == null || !WorldResourceNetworkBridge.Instance.IsSpawned)
                continue;
            if (tool == FarmTool.Axe)
            {
                Tree tree = hit.GetComponentInParent<Tree>();
                if (tree != null && !tree.IsFelled && IsRegisteredTarget(tree, soil.treeCells, hit, grid, filter,
                        position - tree.GetDropPosition()))
                    return tree;
            }
            else
            {
                Rock rock = hit.GetComponentInParent<Rock>();
                if (rock != null && !rock.IsBroken && IsRegisteredTarget(rock, soil.rockCells, hit, grid, filter,
                        position - rock.GetDropPosition()))
                    return rock;
            }
        }
        return null;
    }

    private bool IsRegisteredTarget<T>(T target, Dictionary<Vector3Int, T> nodes, Collider2D hit,
        Tilemap grid, ContactFilter2D filter, Vector2 serverOffset) where T : Component
    {
        Vector3Int anchor = grid.WorldToCell(target.transform.position);
        return serverOffset.sqrMagnitude <= FarmServerReach * FarmServerReach &&
            nodes.TryGetValue(anchor, out T registered) && registered == target &&
            (swingCells.Contains(anchor) || IsColliderInSwing(hit, grid, filter));
    }

    private bool IsColliderInSwing(Collider2D target, Tilemap grid, ContactFilter2D filter)
    {
        Vector2 box = (Vector2)grid.cellSize * 0.9f;
        foreach (Vector3Int cell in swingCells)
        {
            Physics2D.OverlapBox(grid.GetCellCenterWorld(cell), box, 0f, filter, cellHits);
            if (cellHits.Contains(target)) return true;
        }
        return false;
    }

    private ToolConfigEntry GetFarmConfig(ItemData item)
    {
        if (farmToolConfigs == null || farmToolConfigs.Length == 0)
        {
            ToolConfigDatabase fallback = ToolConfigDatabase.Instance;
            return fallback != null && fallback.TryGetConfig(item, out ToolConfigEntry entry) ? entry : null;
        }

        string tag = item.ToolType.ToString();
        foreach (ToolConfigDatabase database in farmToolConfigs)
        {
            if (database != null && string.Equals(database.ConfigTag, tag, StringComparison.OrdinalIgnoreCase) &&
                database.TryGetConfig(item, out ToolConfigEntry entry)) return entry;
        }
        foreach (ToolConfigDatabase database in farmToolConfigs)
        {
            if (database != null && database.TryGetConfig(item, out ToolConfigEntry entry)) return entry;
        }
        return null;
    }

    private static ContactFilter2D CreateFilter(LayerMask mask, bool useTriggers)
    {
        ContactFilter2D filter = new ContactFilter2D { useTriggers = useTriggers };
        filter.SetLayerMask(mask);
        return filter;
    }

    private void SetHighlight(SpriteRenderer next)
    {
        if (highlighted == next) return;
        if (highlighted != null)
            highlighted.SetPropertyBlock(originalProperties.isEmpty ? null : originalProperties);

        highlighted = next;
        if (highlighted == null) return;

        Material material = highlighted.sharedMaterial;
        if (material == null || !material.HasProperty(TintProperty))
        {
            highlighted = null;
            return;
        }

        // Leave SpriteRenderer.color available to canopy fades and crop/season visuals.
        highlighted.GetPropertyBlock(originalProperties);
        highlighted.GetPropertyBlock(highlightProperties);
        Color tint = originalProperties.HasColor(TintProperty)
            ? originalProperties.GetColor(TintProperty)
            : material.GetColor(TintProperty);
        highlightProperties.SetColor(TintProperty, tint * new Color(highlightTint.r, highlightTint.g, highlightTint.b, 1f));
        highlighted.SetPropertyBlock(highlightProperties);
    }
}
