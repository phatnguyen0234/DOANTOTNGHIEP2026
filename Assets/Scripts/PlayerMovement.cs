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
    public bool isSleeping = false;

    // Pathfinding support
    private Vector2 autoMoveDirection;
    public bool HasManualInput { get; private set; }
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

        // Initialize speed
        moveSpeed = baseSpeed;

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

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Find FarmInputController in the new scene (owner only)
        if (IsOwner)
        {
            _controller = FindFirstObjectByType<FarmInputController>();
        }
    }

    private void HandleStateChanged(PlayerStamina.StaminaState state)
    {
        speedMultiplier = (state == PlayerStamina.StaminaState.Exhausted) ? 0.5f : 1f;
        moveSpeed = baseSpeed * speedMultiplier;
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

        bool isFishing = (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
                         (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing);

        if (isUsingHoe || isFishing || isSleeping)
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

        if (isUsingHoe || isFishing || isSleeping) return;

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
        GetFarmController()?.OnHoeAnimationComplete();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(2f);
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
        GetFarmController()?.OnWaterAnimationComplete();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(2f);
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
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(4f);
    }

    public void UsingPickaxe(Vector2 requestDirection, Vector3 rockPosition)
    {
        if (!IsOwner || isUsingPickaxe) return;
        lastDirection = requestDirection;
        _currentRockPosition = rockPosition;
        isUsingPickaxe = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0f);
        anim.SetTrigger("UsePickaxe");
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
        GetFarmController()?.OnCompleteSickle();
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(2f);
    }

    public void OnCompletePickaxe()
    {
        isUsingPickaxe = false;
        PlayerStamina.GetLocalPlayerStamina()?.ConsumeStamina(4f);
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