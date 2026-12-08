using System;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private CharacterStats characterStats;
    [SerializeField] private float baseSpeed;
    [SerializeField] private Rigidbody2D rb;
    [SerializeField] private Animator anim;
    [SerializeField] private SpriteRenderer spriteRenderer;
    public Vector2 lastDirection = Vector2.down;
    public Vector2 FacingDirection => lastDirection;
    public bool isUsingHoe = false;
    public bool isUsingWater = false;
    public bool isUsingAxe = false;
    public bool isUsingPickaxe = false;
    public bool isUsingSickle = false;
    public bool isUsingShovel = false;
    public bool isUsingSword = false;
    public bool isSleeping = false; // Bed bật trong lúc màn hình tối khi ngủ để khoá di chuyển
    Vector2 moveDirection;
    [SerializeField] private FarmInputController controller;
    [SerializeField] private GameObject particleLeafPrefab;
    [SerializeField] private GameObject particleRockPrefab;
    Vector3 currentTreePostion;
    Vector3 currentRockPosition;

    public static PlayerMovement instance;

    // Hướng tự đi do MapNavigator (tìm đường A*) đặt mỗi bước vật lý; phím bấm luôn được ưu tiên hơn.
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
    private float multipleIndex = 1f;
    public float MoveSpeed => moveSpeed;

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

    public void SetAutoMoveDirection(Vector2 direction)
    {
        autoMoveDirection = Vector2.ClampMagnitude(direction, 1f);
    }

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else if (instance != this)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        ResolveCharacterStats();
        RefreshMoveSpeed();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        PlayerStamina.onStateStaminaChanged += HandleStateChanged;
        ResolveCharacterStats();
        SubscribeStats();
        RefreshMoveSpeed();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        PlayerStamina.onStateStaminaChanged -= HandleStateChanged;
        UnsubscribeStats();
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
        if (characterStats == null)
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
        moveSpeed = Mathf.Max(0.5f, effectiveBase) * multipleIndex;
    }

    private void HandleStateChanged(PlayerStamina.state state)
    {
        if (state == PlayerStamina.state.exhausted)
        {
            multipleIndex = 0.5f;
        }
        else multipleIndex = 1f;
        RefreshMoveSpeed();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResetMovementLocks();
        controller = FindAnyObjectByType<FarmInputController>(FindObjectsInactive.Exclude);
    }

    // Update is called once per frame
    void Update()
    {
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

        if (isUsingHoe || isUsingSword || isFishing || isSleeping || IsMovementLocked)
        {
            moveDirection = Vector2.zero;
            HasManualInput = false;
            anim.SetFloat("Speed", 0f);
            return;
        }

        float x = Input.GetAxisRaw("Horizontal");
        float y = Input.GetAxisRaw("Vertical");

        moveDirection = new Vector2(x, y).normalized;
        HasManualInput = moveDirection != Vector2.zero;
        if (!HasManualInput) moveDirection = autoMoveDirection;

        UpdateAnimation();
    }

    public bool TryUseHoe(Vector2 requestFaceDirection)
    {
        if (isUsingHoe) return false;
        if(requestFaceDirection != Vector2.zero)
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

    public void OnHoeAnimationComplete()
    {
        if (!isUsingHoe) return;
        isUsingHoe = false;
        if (controller != null) controller.OnHoeAnimationComplete();
        // PlayerStamina.Instance.ConsumeStamina(2f);
    }

    public void TryUseShovel(Vector2 requestFaceDirection)
    {
        if (isUsingShovel) return;
        if (requestFaceDirection != Vector2.zero)
        {
            lastDirection = requestFaceDirection.normalized;
        }
        //if(lastDirection.x < 0) spriteRenderer.flipX = true;
        //else if (lastDirection.x > 0) spriteRenderer.flipX = false;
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
        if (controller != null) controller.OnShovelAnimationComplete();
        // PlayerStamina.Instance.ConsumeStamina(2f);
    }

    public void UsingWater(Vector2 requestFaceDirection)
    {
        if (isUsingWater) return;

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
        if (controller != null) controller.OnWaterAnimationComplete();
        // PlayerStamina.Instance.ConsumeStamina(2f);
    }

    public void UsingAxe(Vector2 requestFaceDirect, Vector3 treePosition)
    {
        if (isUsingAxe) return;
        if(requestFaceDirect != Vector2.zero)
        {
            lastDirection = requestFaceDirect.normalized;
        }
        currentTreePostion = treePosition;
        isUsingAxe = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0);
        anim.SetTrigger("UseAxe");
    }

    public void OnAxeAnimationComplete()
    {
        isUsingAxe = false;
        // PlayerStamina.Instance.ConsumeStamina(4f);
    }

    public void UsingPickaxe(Vector2 requestDirection, Vector3 rockPosition, float animSpeed = 1f)
    {
        if (isUsingPickaxe) return;
        lastDirection = requestDirection;
        currentRockPosition = rockPosition;
        isUsingPickaxe = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0);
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
        if (isUsingSickle) return;
        if(requestDirection != Vector2.zero)
        {
            lastDirection = requestDirection.normalized;
        }
        //if(lastDirection.x < 0) spriteRenderer.flipX = true;
        //else spriteRenderer.flipX = false;
        isUsingSickle = true;
        moveDirection = Vector2.zero;
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", 0);
        anim.SetTrigger("UseSickle");
    }

    public void OnSickleAnimationComplete()
    {
        isUsingSickle = false;
        if (controller != null) controller.OnCompleteSickle();
        // PlayerStamina.Instance.ConsumeStamina(2f);
    }

    public void OnCompletePickaxe()
    {
        isUsingPickaxe = false;
        pickaxeSafetyTimer = 0f;
        // PlayerStamina.Instance.ConsumeStamina(4f);
    }

    public void UsingSword(Vector2 requestDirection, float animSpeed = 1f)
    {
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
            // Safety fallback phòng trường hợp clip bị cắt ngang bởi Knockout/đổi scene
            swordSafetyTimer = Mathf.Clamp(0.45f / Mathf.Max(0.5f, animSpeed), 0.18f, 0.65f);
        }
        else
        {
            // Nếu chưa chạy Builder tạo clip Sword trong Player.controller -> chỉ dừng ngắn 0.15s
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
        GameObject effect = Instantiate(particleLeafPrefab, currentTreePostion, Quaternion.identity);
        Destroy(effect, 2f);
    }

    public void RockEffect()
    {
        GameObject effect = Instantiate(particleRockPrefab, currentRockPosition, Quaternion.identity);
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

    private void UpdateAnimation()
    {
        if(moveDirection != Vector2.zero)
        {
            if (Mathf.Abs(moveDirection.x) > Mathf.Abs(moveDirection.y))
            {
                lastDirection = new Vector2(Mathf.Sign(moveDirection.x), 0f);
            }
            else lastDirection = new Vector2(0f, Mathf.Sign(moveDirection.y));
        }
        
        anim.SetFloat("MoveX", lastDirection.x);
        anim.SetFloat("MoveY", lastDirection.y);
        anim.SetFloat("Speed", moveDirection.magnitude);
    }

    private void FixedUpdate()
    {
        bool isFishing = (FishingController.Instance != null && FishingController.Instance.IsFishing) ||
                         (FishingQuickTester.Instance != null && FishingQuickTester.Instance.IsFishing);

        if (isUsingHoe || isUsingSword || isFishing || isSleeping || IsMovementLocked) return;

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
}