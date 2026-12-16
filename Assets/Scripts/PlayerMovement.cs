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
    public bool HasManualInput { get; private set; }
    public bool IsMovementLocked => movementLockCount > 0;
    public bool IsInKnockback => knockbackTimer > 0f;
    private float moveSpeed;
    private float speedMultiplier = 1f;
    public float MoveSpeed => moveSpeed;

    // Internal references
    private FarmInputController _controller;
    private Vector3 _currentTreePosition;
    private Vector3 _currentRockPosition;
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
        isUsingShovel = false;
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
        if (!IsOwner) return;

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

        bool isFishing = (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
                         (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing);

        if (isUsingHoe || isUsingSword || isFishing || isSleeping || IsMovementLocked || isCutSceneLoaded)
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
    }

    private void FixedUpdate()
    {
        // Only owner moves the Rigidbody (NetworkTransform syncs to others)
        if (!IsOwner) return;

        bool isFishing = (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
                         (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing);

        if (isUsingHoe || isUsingSword || isFishing || isSleeping || IsMovementLocked || isCutSceneLoaded) return;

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

        Vector2 direction = HasManualInput ? moveDirection : autoMoveDirection;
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
        anim.SetFloat("Speed", HasManualInput ? moveDirection.magnitude : 0f);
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

    public void TryUseShovel(Vector2 requestFaceDirection)
    {
        if (!IsOwner || isUsingShovel) return;
        if (requestFaceDirection != Vector2.zero)
        {
            lastDirection = requestFaceDirection.normalized;
        }
        isUsingShovel = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UseShovel");
    }

    public void OnShovelAnimationComplete()
    {
        if (!isUsingShovel) return;
        isUsingShovel = false;
        GetFarmController()?.OnShovelAnimationComplete();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(2f);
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
    }

    public void OnAxeAnimationComplete()
    {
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

    public void LeafEffect()
    {
        if (particleLeafPrefab != null)
        {
            GameObject effect = Instantiate(particleLeafPrefab, _currentTreePosition, Quaternion.identity);
            Destroy(effect, 2f);
        }
    }

    public void RockEffect()
    {
        if (particleRockPrefab != null)
        {
            GameObject effect = Instantiate(particleRockPrefab, _currentRockPosition, Quaternion.identity);
            Destroy(effect, 2f);
        }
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