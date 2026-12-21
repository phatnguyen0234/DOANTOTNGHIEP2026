using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

/// <summary>
/// Player movement component - Owner-authoritative via NetworkTransform.
/// Input is gated by IsOwner (handled by FarmInputController).
/// Legacy singleton bridge maintained for backward compatibility.
/// </summary>
public class PlayerMovement : NetworkBehaviour
{
    [Header("Movement Settings")]
    [Tooltip("Optional. When bound, MoveSpeed stat overrides baseSpeed.")]
    [SerializeField] private CharacterStats characterStats;
    [SerializeField] private float baseSpeed = 5f;
    [SerializeField] private Rigidbody2D rb;
    [SerializeField] private Animator anim;
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Header("Particle Effects")]
    [SerializeField] private GameObject particleLeafPrefab;
    [SerializeField] private GameObject particleRockPrefab;

    [Header("Footstep SFX")]
    [Tooltip("World units traveled between footstep sounds (~2.55 units = ~0.51s at baseSpeed 5).")]
    [SerializeField, Min(0.3f)] private float footstepDistanceInterval = 2.55f;
    private float _footstepDistanceAccum;
    private Vector2 _lastFootstepSamplePos;
    private bool _hasFootstepSamplePos;
    private static readonly System.Collections.Generic.List<Collider2D> _surfaceHitBuffer = new System.Collections.Generic.List<Collider2D>(8);
    private static ContactFilter2D _surfaceContactFilter = ContactFilter2D.noFilter;
    private static readonly System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap> _cachedWaterTilemaps = new System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap>(2);
    private static readonly System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap> _cachedWoodTilemaps = new System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap>(2);
    private static readonly System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap> _cachedStoneTilemaps = new System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap>(2);
    private static SceneHandle _cachedSurfaceSceneHandle = SceneHandle.None;

    // Public state (synced via NetworkVariables in PlayerNetworkAvatar)
    public Vector2 lastDirection = Vector2.down;
    public Vector2 FacingDirection => lastDirection;

    // Tool usage states (triggered by FarmInputController via Animation Events)
    public bool isUsingHoe = false;
    public bool isUsingWater = false;
    public bool isUsingAxe = false;
    public bool isUsingPickaxe = false;
    public bool isUsingSickle = false;
    public bool isUsingShovel = false;
    public bool isUsingSword = false;
    public bool isSleeping = false;
    public bool isCutSceneLoaded = false;

    // Pathfinding support
    private Vector2 autoMoveDirection;
    private int movementLockCount = 0;
    private Vector2 knockbackVelocity;
    private float knockbackTimer = 0f;
    private float knockbackTotalDuration = 0.14f;
    private float swordSafetyTimer = 0f;
    private float pickaxeSafetyTimer = 0f;
    private bool movementWasSuppressed;
    public bool HasManualInput { get; private set; }
    public bool IsMovementLocked => movementLockCount > 0;
    public bool IsInKnockback => knockbackTimer > 0f;
    private float moveSpeed;
    private float speedMultiplier = 1f;
    public float MoveSpeed => moveSpeed;

    // Internal references
    private FarmInputController _controller;
    private FarmInputController shovelSwingController;
    private int shovelStartFrame;
    private static readonly int ShovelState = Animator.StringToHash("Shovel");
    private Vector3 _currentTreePosition;
    private Vector3 _currentRockPosition;
    private float _nextRemoteResourceSwing;
    private NetworkObject _networkObject;

    // Legacy singleton bridge (non-destructive, per-player)
    public static PlayerMovement Instance { get; private set; }

    // Legacy lowercase instance for backward compatibility (SaveManager, Bed, etc.)
    public static PlayerMovement instance => Instance;

    public override void OnNetworkSpawn()
    {
        _networkObject = NetworkObject;

        // Initialize speed (CharacterStats MoveSpeed when available)
        ResolveCharacterStats();
        SubscribeStats();
        RefreshMoveSpeed();

        // [MP-HOOK] Subscribe to stamina state changes regardless of spawn order
        PlayerStamina.onStateStaminaChanged += HandleStateChanged;

        // Scene loaded callback for finding FarmInputController
        SceneManager.sceneLoaded += OnSceneLoaded;

        // Legacy bridge: only set for local player
        if (IsOwner)
        {
            Instance = this;
            // [MP-HOOK] Keep owner-authoritative movement on the 2D gameplay plane.
            Vector3 spawnPosition = transform.position;
            spawnPosition.z = 0f;
            transform.position = spawnPosition;

            // [MP-HOOK] Resolve FarmInputController immediately for already-loaded scene
            _controller = GetComponentInChildren<FarmInputController>(true);
            if (_controller == null)
            {
                _controller = FindFirstObjectByType<FarmInputController>();
            }
            if (anim != null)
            {
                anim.SetFloat("Speed", 0f);
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        CancelShovelSwing();
        // [MP-HOOK] Always unsubscribe static event
        PlayerStamina.onStateStaminaChanged -= HandleStateChanged;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        UnsubscribeStats();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void BindCharacterStats(CharacterStats stats)
    {
        UnsubscribeStats();
        characterStats = stats;
        SubscribeStats();
        RefreshMoveSpeed();
    }

    private void ResolveCharacterStats()
    {
        if (characterStats == null)
        {
            characterStats = GetComponent<CharacterStats>();
        }
        // Only fall back to the global singleton for the local / offline player, never for a remote avatar.
        if (characterStats == null && (!IsSpawned || IsOwner))
        {
            characterStats = CharacterStats.Instance;
        }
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
        if (statType == StatType.MoveSpeed)
        {
            RefreshMoveSpeed();
        }
    }

    private void RefreshMoveSpeed()
    {
        float effectiveBase = characterStats != null
            ? characterStats.GetValue(StatType.MoveSpeed)
            : baseSpeed;
        moveSpeed = Mathf.Max(0.5f, effectiveBase) * speedMultiplier;
    }

    public void SetMovementLocked(bool locked)
    {
        if (locked)
        {
            movementLockCount++;
            moveDirection = Vector2.zero;
            autoMoveDirection = Vector2.zero;
            knockbackVelocity = Vector2.zero;
            knockbackTimer = 0f;
            isUsingSword = false;
            swordSafetyTimer = 0f;
            HasManualInput = false;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (anim != null) anim.SetFloat("Speed", 0f);
        }
        else
        {
            movementLockCount = Mathf.Max(0, movementLockCount - 1);
        }
    }

    public void ResetMovementLocks()
    {
        movementLockCount = 0;
        knockbackVelocity = Vector2.zero;
        knockbackTimer = 0f;
        isUsingHoe = false;
        isUsingWater = false;
        isUsingAxe = false;
        isUsingPickaxe = false;
        pickaxeSafetyTimer = 0f;
        isUsingSickle = false;
        CancelShovelSwing();
        isUsingSword = false;
        swordSafetyTimer = 0f;

        ResetToolAnimatorTriggers();
    }

    private void ResetToolAnimatorTriggers()
    {
        if (anim == null || anim.runtimeAnimatorController == null) return;

        string[] triggers = { "UseHoe", "UseWater", "UseAxe", "UsePickaxe", "UseSickle", "UseShovel", "UseSword" };
        for (int i = 0; i < triggers.Length; i++)
        {
            if (HasAnimatorParameter(triggers[i], AnimatorControllerParameterType.Trigger))
            {
                anim.ResetTrigger(triggers[i]);
            }
        }
    }

    public void ApplyKnockback(Vector2 direction, float speed, float duration = 0.14f)
    {
        if (direction.sqrMagnitude <= 0.0001f || speed <= 0f || duration <= 0f) return;
        knockbackVelocity = direction.normalized * speed;
        knockbackTotalDuration = Mathf.Max(0.02f, duration);
        knockbackTimer = knockbackTotalDuration;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResetMovementLocks();
        _hasFootstepSamplePos = false;
        _footstepDistanceAccum = 0f;
        _cachedSurfaceSceneHandle = SceneHandle.None;

        // Find FarmInputController in the new scene (owner only)
        if (IsOwner)
        {
            _controller = FindFirstObjectByType<FarmInputController>();
        }
    }

    private void HandleStateChanged(PlayerStamina.StaminaState state)
    {
        speedMultiplier = (state == PlayerStamina.StaminaState.Exhausted) ? 0.5f : 1f;
        RefreshMoveSpeed();
    }

    // Legacy event subscriptions for backward compatibility
    public static event Action<float, float> onStaminaChanged
    {
        add
        {
            if (PlayerStamina.Instance != null) PlayerStamina.onStaminaChanged += value;
        }
        remove
        {
            if (PlayerStamina.Instance != null) PlayerStamina.onStaminaChanged -= value;
        }
    }

    public static event Action<PlayerStamina.StaminaState> onStateStaminaChanged
    {
        add
        {
            if (PlayerStamina.Instance != null) PlayerStamina.onStateStaminaChanged += value;
        }
        remove
        {
            if (PlayerStamina.Instance != null) PlayerStamina.onStateStaminaChanged -= value;
        }
    }

    private void Update()
    {
        // Only process input/logic for owner
        if (!IsOwner)
        {
            // [SFX-HOOK] Positional footsteps for remote players without extra network RPCs.
            UpdateFootstepCadence(isMoving: true, isRemote: true);
            return;
        }

        // Safety fallbacks in case the animation event is cut (knockout / scene change)
        if (isUsingSword)
        {
            swordSafetyTimer -= Time.deltaTime;
            if (swordSafetyTimer <= 0f)
            {
                isUsingSword = false;
            }
        }

        if (isUsingPickaxe)
        {
            pickaxeSafetyTimer -= Time.deltaTime;
            if (pickaxeSafetyTimer <= 0f)
            {
                isUsingPickaxe = false;
            }
        }

        // [MP-HOOK] Clear cached movement when local gameplay input is suppressed.
        if (!GameplayInputGate.CanRead || IsMovementSuppressed())
        {
            // Movement locked during tool use / fishing / sleep
            moveDirection = Vector2.zero;
            HasManualInput = false;
            anim.SetFloat("Speed", 0f);
            return;
        }

        // [MP-HOOK] Read owner WASD/Arrow movement input directly
        float x = Input.GetAxisRaw("Horizontal");
        float y = Input.GetAxisRaw("Vertical");

        moveDirection = new Vector2(x, y).normalized;
        HasManualInput = moveDirection != Vector2.zero;
        if (!HasManualInput) moveDirection = autoMoveDirection;

        UpdateAnimation();
        // [SFX-HOOK] Displacement-based material footsteps for local player.
        bool isActivelyMoving = (HasManualInput || autoMoveDirection.sqrMagnitude > 0.01f) && knockbackTimer <= 0f;
        UpdateFootstepCadence(isActivelyMoving, isRemote: false);
    }

    private void UpdateFootstepCadence(bool isMoving, bool isRemote)
    {
        Vector2 currentPos = (!isRemote && rb != null) ? rb.position : (Vector2)transform.position;
        if (!_hasFootstepSamplePos)
        {
            _lastFootstepSamplePos = currentPos;
            _hasFootstepSamplePos = true;
            return;
        }

        float delta = Vector2.Distance(currentPos, _lastFootstepSamplePos);
        _lastFootstepSamplePos = currentPos;

        // Ignore teleports, scene transitions, or stationary frames
        if (!isMoving || delta <= 0.002f || delta > 1.5f)
        {
            if (delta > 1.5f) _footstepDistanceAccum = 0f;
            return;
        }

        if (isSleeping) return;

        _footstepDistanceAccum += delta;
        if (_footstepDistanceAccum >= footstepDistanceInterval)
        {
            _footstepDistanceAccum -= footstepDistanceInterval;
            SFXId stepSfx = ResolveSurfaceFootstepSfx(currentPos);
            SFXManager.Instance?.PlayWorld(stepSfx, currentPos);
        }
    }

    private static void EnsureSurfaceTilemapsCached()
    {
        SceneHandle activeHandle = SceneManager.GetActiveScene().handle;
        if (_cachedSurfaceSceneHandle == activeHandle) return;
        _cachedSurfaceSceneHandle = activeHandle;

        _cachedWaterTilemaps.Clear();
        _cachedWoodTilemaps.Clear();
        _cachedStoneTilemaps.Clear();

        UnityEngine.Tilemaps.Tilemap[] tilemaps = FindObjectsByType<UnityEngine.Tilemaps.Tilemap>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int waterLayer = LayerMask.NameToLayer("Water");
        for (int i = 0; i < tilemaps.Length; i++)
        {
            UnityEngine.Tilemaps.Tilemap tm = tilemaps[i];
            if (tm == null) continue;
            string n = tm.gameObject.name;
            if ((waterLayer >= 0 && tm.gameObject.layer == waterLayer) ||
                n.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _cachedWaterTilemaps.Add(tm);
            }
            else if (n.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Bridge", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _cachedWoodTilemaps.Add(tm);
            }
            else if (n.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Cobble", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _cachedStoneTilemaps.Add(tm);
            }
        }
    }

    private static bool HasTileAtWorldPos(System.Collections.Generic.List<UnityEngine.Tilemaps.Tilemap> maps, Vector2 worldPos)
    {
        for (int i = 0; i < maps.Count; i++)
        {
            UnityEngine.Tilemaps.Tilemap tm = maps[i];
            if (tm != null && tm.HasTile(tm.WorldToCell(worldPos))) return true;
        }
        return false;
    }

    private static SFXId ResolveSurfaceFootstepSfx(Vector2 worldPos)
    {
        EnsureSurfaceTilemapsCached();
        if (HasTileAtWorldPos(_cachedWaterTilemaps, worldPos)) return SFXId.WaterWade;

        _surfaceContactFilter.useTriggers = true;
        _surfaceHitBuffer.Clear();
        int count = Physics2D.OverlapPoint(worldPos, _surfaceContactFilter, _surfaceHitBuffer);

        int waterLayer = LayerMask.NameToLayer("Water");
        bool hasWood = HasTileAtWorldPos(_cachedWoodTilemaps, worldPos);
        bool hasStone = HasTileAtWorldPos(_cachedStoneTilemaps, worldPos);

        for (int i = 0; i < count; i++)
        {
            Collider2D col = _surfaceHitBuffer[i];
            if (col == null) continue;

            GameObject go = col.gameObject;
            // Read go.tag safely without CompareTag(), which throws if optional surface tags are not defined in TagManager.
            string goTag = go.tag;
            if ((waterLayer >= 0 && go.layer == waterLayer) ||
                string.Equals(goTag, "Water", StringComparison.OrdinalIgnoreCase) ||
                go.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return SFXId.WaterWade;
            }

            if (string.Equals(goTag, "Wood", StringComparison.OrdinalIgnoreCase) ||
                go.name.IndexOf("Wood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                go.name.IndexOf("Bridge", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasWood = true;
            }
            else if (string.Equals(goTag, "Stone", StringComparison.OrdinalIgnoreCase) ||
                     go.name.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     go.name.IndexOf("Cobble", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasStone = true;
            }
        }

        if (hasWood) return SFXId.FootstepWood;
        if (hasStone) return SFXId.FootstepStone;

        string sceneName = SceneManager.GetActiveScene().name;
        if (!string.IsNullOrEmpty(sceneName) && sceneName.IndexOf("Mine", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return SFXId.FootstepStone;
        }

        return SFXId.FootstepGrass;
    }

    internal bool IsMovementSuppressed()
    {
        return isUsingHoe || isUsingWater || isUsingAxe || isUsingPickaxe || isUsingSickle ||
               isUsingShovel || isUsingSword || isSleeping || IsMovementLocked || isCutSceneLoaded ||
               (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
               (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing);
    }

    private void FixedUpdate()
    {
        // Only owner moves the Rigidbody (NetworkTransform syncs to others)
        if (!IsOwner) return;

        if (IsMovementSuppressed())
        {
            if (!movementWasSuppressed)
            {
                // FixedUpdate can observe the lock before Update clears the last input sample.
                moveDirection = Vector2.zero;
                HasManualInput = false;
                rb.linearVelocity = Vector2.zero;
                movementWasSuppressed = true;
            }
            return;
        }
        movementWasSuppressed = false;

        if (knockbackTimer > 0f)
        {
            float ratio = Mathf.Clamp01(knockbackTimer / knockbackTotalDuration);
            Vector2 knockStep = knockbackVelocity * ratio * Time.fixedDeltaTime;
            rb.MovePosition(rb.position + knockStep);
            knockbackTimer = Mathf.Max(0f, knockbackTimer - Time.fixedDeltaTime);
            if (knockbackTimer <= 0f)
            {
                knockbackVelocity = Vector2.zero;
            }
            return;
        }

        // [MP-HOOK] Physics can run before Update clears the previous input sample.
        Vector2 direction = Vector2.zero;
        if (GameplayInputGate.CanRead) direction = HasManualInput ? moveDirection : autoMoveDirection;
        Vector2 movePosition = rb.position + direction * moveSpeed * Time.fixedDeltaTime;
        rb.MovePosition(movePosition);
    }

    // Movement direction set by FarmInputController (owner only)
    private Vector2 moveDirection;
    public void SetMoveDirection(Vector2 direction, bool hasManualInput)
    {
        if (!IsOwner) return;
        moveDirection = direction;
        HasManualInput = hasManualInput;
    }

    public void SetAutoMoveDirection(Vector2 direction)
    {
        autoMoveDirection = Vector2.ClampMagnitude(direction, 1f);
    }

    private void UpdateAnimation()
    {
        if (moveDirection != Vector2.zero)
        {
            if (Mathf.Abs(moveDirection.x) > Mathf.Abs(moveDirection.y))
            {
                lastDirection = new Vector2(Mathf.Sign(moveDirection.x), 0f);
            }
            else
            {
                lastDirection = new Vector2(0f, Mathf.Sign(moveDirection.y));
            }
        }

        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        // [MP-HOOK] BF-16: MapNavigator auto-move (L) also drives the walk animation.
        anim.SetFloat("Speed", (HasManualInput ? moveDirection : autoMoveDirection).magnitude);
    }

    // ==================== TOOL USAGE METHODS (Called by FarmInputController) ====================

    public bool TryUseHoe(Vector2 requestFaceDirection)
    {
        if (!IsOwner || isUsingHoe) return false;
        if (requestFaceDirection != Vector2.zero)
        {
            lastDirection = requestFaceDirection.normalized;
        }
        isUsingHoe = true;
        moveDirection = Vector2.zero;

        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseHoe");
        // [SFX-HOOK] Play once per valid hoe action at swing start (0.48s clip aligns with 0.50s till completion).
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Hoe, transform.position);
        return true;
    }

    // [MP-HOOK] Lazy fallback in case FarmInputController spawned/enabled after PlayerMovement
    private FarmInputController GetFarmController()
    {
        if (_controller == null || !_controller.gameObject.activeInHierarchy)
        {
            _controller = GetComponentInChildren<FarmInputController>(true);
            if (_controller == null) _controller = FindFirstObjectByType<FarmInputController>();
        }
        return _controller;
    }

    public void OnHoeAnimationComplete()
    {
        if (!isUsingHoe) return;
        isUsingHoe = false;
        FarmInputController farmController = GetFarmController();
        float staminaCost = farmController != null ? farmController.PendingHoeStaminaCost : 2f;
        farmController?.OnHoeAnimationComplete();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(staminaCost);
    }

    internal bool TryUseShovel(Vector2 requestFaceDirection, FarmInputController farmController)
    {
        if (!IsOwner || IsMovementSuppressed() || anim == null || !anim.isActiveAndEnabled ||
            !HasAnimatorParameter("UseShovel", AnimatorControllerParameterType.Trigger) ||
            anim.GetCurrentAnimatorStateInfo(0).shortNameHash == ShovelState) return false;
        if (requestFaceDirection != Vector2.zero)
        {
            lastDirection = requestFaceDirection.normalized;
        }
        isUsingShovel = true;
        shovelSwingController = farmController;
        shovelStartFrame = Time.frameCount;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseShovel");
        // [SFX-HOOK] Play once per valid shovel action when digging begins.
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Shovel, transform.position);
        return true;
    }

    private void LateUpdate()
    {
        if (!isUsingShovel || Time.frameCount == shovelStartFrame) return;

        // An interrupted animation can leave without firing its completion event.
        if (!IsOwner || anim == null || !anim.isActiveAndEnabled ||
            anim.GetCurrentAnimatorStateInfo(0).shortNameHash != ShovelState)
        {
            CancelShovelSwing();
        }
    }

    private void CancelShovelSwing()
    {
        if (isUsingShovel && HasAnimatorParameter("UseShovel", AnimatorControllerParameterType.Trigger))
        {
            anim.ResetTrigger("UseShovel");
        }
        isUsingShovel = false;
        if (shovelSwingController != null) shovelSwingController.CancelShovelSwing();
        shovelSwingController = null;
    }

    public void OnShovelAnimationComplete()
    {
        if (!isUsingShovel) return;
        isUsingShovel = false;
        FarmInputController farmController = shovelSwingController;
        shovelSwingController = null;
        if (IsOwner && farmController != null && farmController.OnShovelAnimationComplete(this))
        {
            PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(2f);
        }
    }

    public void UsingWater(Vector2 requestFaceDirection)
    {
        if (!IsOwner || isUsingWater) return;
        if (requestFaceDirection != Vector2.zero)
        {
            lastDirection = requestFaceDirection.normalized;
        }
        isUsingWater = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseWater");
        // [SFX-HOOK] Trigger watering SFX when pouring animation starts (instead of 0.7s completion).
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Water, transform.position);
    }

    public void OnWaterAnimationComplete()
    {
        isUsingWater = false;
        FarmInputController farmController = GetFarmController();
        float staminaCost = farmController != null ? farmController.PendingWaterStaminaCost : 2f;
        farmController?.OnWaterAnimationComplete();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(staminaCost);
    }

    public void UsingAxe(Vector2 requestFaceDirect, Vector3 treePosition)
    {
        if (!IsOwner || isUsingAxe) return;
        if (requestFaceDirect != Vector2.zero)
        {
            lastDirection = requestFaceDirect.normalized;
        }
        _currentTreePosition = treePosition;
        isUsingAxe = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseAxe");
        // [SFX-HOOK] Play once per valid axe swing aligned with LeafEffect (t=0).
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Axe, _currentTreePosition);
    }

    public void OnAxeAnimationComplete()
    {
        if (IsSpawned && !IsOwner) return;
        isUsingAxe = false;
        FarmInputController farmController = GetFarmController();
        float staminaCost = farmController != null ? farmController.PendingAxeStaminaCost : 4f;
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(staminaCost);
    }

    public void UsingPickaxe(Vector2 requestDirection, Vector3 rockPosition, float animSpeed = 1f)
    {
        if (!IsOwner || isUsingPickaxe) return;
        lastDirection = requestDirection;
        _currentRockPosition = rockPosition;
        isUsingPickaxe = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        float clampedSpeed = Mathf.Clamp(animSpeed, 0.5f, 2.5f);
        if (HasAnimatorParameter("PickaxeSpeed", AnimatorControllerParameterType.Float))
        {
            anim.SetFloat("PickaxeSpeed", clampedSpeed);
        }
        anim.SetTrigger("UsePickaxe");
        pickaxeSafetyTimer = Mathf.Clamp(0.65f / clampedSpeed, 0.20f, 1.10f);
        // [SFX-HOOK] Play once per valid pickaxe hit aligned with RockEffect (t=0).
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Pickaxe, _currentRockPosition);
    }

    public void TryUseSickle(Vector2 requestDirection)
    {
        if (!IsOwner || isUsingSickle) return;
        if (requestDirection != Vector2.zero)
        {
            lastDirection = requestDirection.normalized;
        }
        isUsingSickle = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseSickle");
        // [SFX-HOOK] Play once per valid sickle swing immediately instead of waiting 0.50s for idle return.
        SFXManager.Instance?.PlayWorldNetworked(SFXId.Sickle, transform.position);
    }

    public void OnSickleAnimationComplete()
    {
        isUsingSickle = false;
        FarmInputController farmController = GetFarmController();
        float staminaCost = farmController != null ? farmController.PendingSickleStaminaCost : 2f;
        farmController?.OnCompleteSickle();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(staminaCost);
    }

    public void OnCompletePickaxe()
    {
        if (IsSpawned && !IsOwner) return;
        isUsingPickaxe = false;
        pickaxeSafetyTimer = 0f;
        FarmInputController farmController = GetFarmController();
        float staminaCost = farmController != null ? farmController.PendingPickaxeStaminaCost : 4f;
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(staminaCost);
    }

    public void UsingSword(Vector2 requestDirection, float animSpeed = 1f)
    {
        if (!IsOwner) return;
        if (requestDirection != Vector2.zero)
        {
            SetFacingDirection(requestDirection);
        }

        isUsingSword = true;
        moveDirection = Vector2.zero;

        bool hasSwordTrigger = HasAnimatorParameter("UseSword", AnimatorControllerParameterType.Trigger);
        if (anim != null && hasSwordTrigger)
        {
            anim.SetFloat("MoveX", lastDirection.x);
            anim.SetFloat("MoveY", lastDirection.y);
            anim.SetFloat("Speed", 0f);
            if (HasAnimatorParameter("SwordSpeed", AnimatorControllerParameterType.Float))
            {
                anim.SetFloat("SwordSpeed", Mathf.Clamp(animSpeed, 0.5f, 2.5f));
            }
            anim.ResetTrigger("UseSword");
            anim.SetTrigger("UseSword");
            // Safety fallback in case the clip is interrupted by knockout / scene change
            swordSafetyTimer = Mathf.Clamp(0.45f / Mathf.Max(0.5f, animSpeed), 0.18f, 0.65f);
        }
        else
        {
            // Sword clip not built in Player.controller yet -> short 0.15s pause only
            swordSafetyTimer = 0.15f;
        }
    }

    public void OnCompleteSword()
    {
        isUsingSword = false;
        swordSafetyTimer = 0f;
    }

    private bool HasAnimatorParameter(string paramName, AnimatorControllerParameterType type)
    {
        if (anim == null || anim.runtimeAnimatorController == null) return false;
        AnimatorControllerParameter[] parameters = anim.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].type == type && parameters[i].name == paramName)
            {
                return true;
            }
        }
        return false;
    }

    // [MP-HOOK] Play the authored animation and particles on the observer's avatar.
    public void PlayRemoteResourceSwing(bool isAxe, Vector3 target, float speed)
    {
        if (IsOwner || anim == null || Time.unscaledTime < _nextRemoteResourceSwing) return;

        // One area swing can hit several nodes in the same network tick.
        _nextRemoteResourceSwing = Time.unscaledTime + 0.08f;
        Vector2 direction = (target - transform.position).normalized;
        anim.SetFloat("MoveX", direction.x);
        anim.SetFloat("MoveY", direction.y);
        anim.SetFloat("Speed", 0f);
        if (isAxe)
        {
            anim.SetTrigger("UseAxe");
            PlayResourceEffect(particleLeafPrefab, target);
        }
        else
        {
            if (HasAnimatorParameter("PickaxeSpeed", AnimatorControllerParameterType.Float))
                anim.SetFloat("PickaxeSpeed", speed);
            anim.SetTrigger("UsePickaxe");
            PlayResourceEffect(particleRockPrefab, target);
        }
    }

    public void LeafEffect()
    {
        if (!IsSpawned || IsOwner) PlayResourceEffect(particleLeafPrefab, _currentTreePosition);
    }

    public void RockEffect()
    {
        if (!IsSpawned || IsOwner) PlayResourceEffect(particleRockPrefab, _currentRockPosition);
    }

    private static void PlayResourceEffect(GameObject prefab, Vector3 position)
    {
        if (prefab == null) return;
        GameObject effect = Instantiate(prefab, position, Quaternion.identity);
        Destroy(effect, 2f);
    }

    public void SetFacingDirection(Vector2 direction)
    {
        if (direction != Vector2.zero)
        {
            if (Mathf.Abs(direction.x) >= Mathf.Abs(direction.y))
            {
                lastDirection = new Vector2(Mathf.Sign(direction.x), 0f);
            }
            else
            {
                lastDirection = new Vector2(0f, Mathf.Sign(direction.y));
            }

            if (anim != null)
            {
                anim.SetFloat("MoveX", lastDirection.x);
                anim.SetFloat("MoveY", lastDirection.y);
                anim.SetFloat("Speed", 0f);
            }
        }
    }

}
