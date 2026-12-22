using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

// Nhạc trưởng điều phối toàn bộ hệ thống câu cá (Fishing System Coordinator)
public class FishingController : MonoBehaviour
{
    [Header("Dependencies")]
    [Tooltip("Tham chiếu tới PlayerMovement.")]
    [SerializeField] private PlayerMovement playerMovement;

    [Tooltip("Tham chiếu tới CastingController.")]
    [SerializeField] private CastingController castingController;

    [Tooltip("Tham chiếu tới FishSpawner.")]
    [SerializeField] private FishSpawner fishSpawner;

    [Tooltip("Tham chiếu tới FishingMinigame.")]
    [SerializeField] private FishingMinigame minigame;

    [Tooltip("Tham chiếu tới Inventory của người chơi.")]
    [SerializeField] private Inventory inventory;

    [Tooltip("Tham chiếu tới ItemDropSpawner (tùy chọn).")]
    [SerializeField] private ItemDropSpawner itemDropSpawner;

    [Tooltip("Tham chiếu tới WaterDetector.")]
    [SerializeField] private WaterDetector waterDetector;

    [Header("Fallback Rewards Config")]
    [Tooltip("Dữ liệu loài cá mặc định nếu chưa cấu hình FishSpawner hoặc không tìm thấy cá.")]
    [SerializeField] private FishData fallbackFishData;

    [Tooltip("Vật phẩm ItemData cá nhận được nếu FishData chưa có RewardItemData.")]
    [SerializeField] private ItemData fallbackFishItem;

    [Header("UI Dependencies")]
    [SerializeField] private FishingPowerBarUI powerBarUI;
    [SerializeField] private FishBiteIndicatorUI biteIndicatorUI;
    [SerializeField] private FishingResultUI resultUI;

    [Header("Default Rod Config")]
    [SerializeField] private FishingRodData defaultRodData;

    [Header("Bite Flow")]
    [Tooltip("Thời gian chờ từ lúc giật cần thành công tới khi mở Minigame (giây).")]
    [SerializeField, Min(0f)] private float hookToMinigameDelay = 0.3f;

    public FishingStateMachine StateMachine { get; private set; }
    public FishingState CurrentState => StateMachine != null ? StateMachine.CurrentState : FishingState.Idle;
    public bool IsFishing => CurrentState != FishingState.Idle;

    // Sự kiện toàn cục cho các hệ thống khác lắng nghe
    public event Action<FishingState> OnFishingStateChanged;
    public event Action<FishingResult> OnFishingFinished;

    private FishingRodData activeRodData;
    private FishingSpotData currentSpotData;
    private FishData targetFish;
    private float biteTimer;
    private float reactionTimer;
    private Coroutine pendingMinigameRoutine;
    private readonly Queue<PendingOverflowReward> pendingOverflowRewards = new Queue<PendingOverflowReward>();
    private PendingOverflowReward activeOverflowReward;
    private bool hasActiveOverflowReward;
    private float nextOverflowRetryTime;
    private const float OverflowRetryInterval = 1f;

    private struct PendingOverflowReward
    {
        public ItemData item;
        public int amount;
        public Vector3 origin;
    }

    public static FishingController Instance { get; private set; }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        StateMachine = new FishingStateMachine();
        StateMachine.OnStateChanged += HandleStateChanged;

        ResolveDependencies();
    }

    private void Start()
    {
        ResolveDependencies();
        BindEvents();
    }

    private void OnDestroy()
    {
        UnbindEvents();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void ResolveDependencies()
    {
        // [MP-HOOK] In multiplayer, bind to the local owner's PlayerMovement rather than static/remote instances.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && PlayerNetworkAvatar.LocalInstance != null)
            playerMovement = PlayerNetworkAvatar.LocalInstance.PlayerMovement;
        else if (PlayerMovement.instance != null) playerMovement = PlayerMovement.instance;
        else if (playerMovement == null) playerMovement = FindAnyObjectByType<PlayerMovement>();
        if (castingController == null) castingController = GetComponentInChildren<CastingController>();
        if (waterDetector == null) waterDetector = GetComponentInChildren<WaterDetector>();
        if (waterDetector == null) waterDetector = FindAnyObjectByType<WaterDetector>(FindObjectsInactive.Include);
        if (fishSpawner == null) fishSpawner = GetComponentInChildren<FishSpawner>();
        if (fishSpawner == null) fishSpawner = FindAnyObjectByType<FishSpawner>(FindObjectsInactive.Include);
        if (minigame == null) minigame = GetComponentInChildren<FishingMinigame>();
        if (Inventory.Instance != null) inventory = Inventory.Instance;
        else if (inventory == null) inventory = FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        if (itemDropSpawner == null) itemDropSpawner = FindAnyObjectByType<ItemDropSpawner>(FindObjectsInactive.Include);

        if (powerBarUI == null) powerBarUI = FindAnyObjectByType<FishingPowerBarUI>(FindObjectsInactive.Include);
        if (powerBarUI == null)
        {
            var powerBarPrefab = Resources.Load<FishingPowerBarUI>("Prefabs/UI/Powerbar");
            if (powerBarPrefab != null)
            {
                Transform canvasTransform = BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.rootCanvas != null
                    ? BlitzyUI.UIManager.Instance.rootCanvas.transform
                    : null;
                powerBarUI = Instantiate(powerBarPrefab, canvasTransform);
            }
        }
        else if (powerBarUI.transform.parent == null || !powerBarUI.transform.parent.gameObject.activeInHierarchy)
        {
            Transform canvasTransform = BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.rootCanvas != null
                ? BlitzyUI.UIManager.Instance.rootCanvas.transform
                : null;
            if (canvasTransform != null && powerBarUI.transform.parent != canvasTransform)
            {
                powerBarUI.transform.SetParent(canvasTransform, false);
                powerBarUI.transform.localScale = Vector3.one;
                powerBarUI.transform.SetAsLastSibling();
            }
        }
        if (biteIndicatorUI == null) biteIndicatorUI = FindAnyObjectByType<FishBiteIndicatorUI>(FindObjectsInactive.Include);
        if (biteIndicatorUI == null)
        {
            var bitePrefab = Resources.Load<FishBiteIndicatorUI>("Prefabs/UI/FishBiteIndicator");
            if (bitePrefab != null)
            {
                Transform canvasTransform = BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.rootCanvas != null
                    ? BlitzyUI.UIManager.Instance.rootCanvas.transform
                    : null;
                biteIndicatorUI = Instantiate(bitePrefab, canvasTransform);
            }
        }
        if (resultUI == null) resultUI = FindAnyObjectByType<FishingResultUI>(FindObjectsInactive.Include);
    }

    private void BindEvents()
    {
        if (castingController != null)
        {
            castingController.OnPowerChanged += HandlePowerChanged;
            castingController.OnCastCompleted += HandleCastCompleted;
        }

        if (minigame != null)
        {
            minigame.OnMinigameFinished += HandleMinigameFinished;
        }

        FishingScreen.OnAnyFishingFinished += HandleMinigameFinished;

        if (resultUI != null)
        {
            resultUI.OnClosed += HandleResultUIClosed;
        }
    }

    private void UnbindEvents()
    {
        if (castingController != null)
        {
            castingController.OnPowerChanged -= HandlePowerChanged;
            castingController.OnCastCompleted -= HandleCastCompleted;
        }

        if (minigame != null)
        {
            minigame.OnMinigameFinished -= HandleMinigameFinished;
        }

        FishingScreen.OnAnyFishingFinished -= HandleMinigameFinished;

        if (resultUI != null)
        {
            resultUI.OnClosed -= HandleResultUIClosed;
        }
    }

    private void Update()
    {
        if (hasActiveOverflowReward && Time.unscaledTime >= nextOverflowRetryTime)
        {
            TrySpawnPendingOverflowReward();
        }

        switch (CurrentState)
        {
            case FishingState.WaitingForBite:
                UpdateWaitingForBite();
                break;

            case FishingState.FishBite:
                UpdateFishBiteReaction();
                break;
        }
    }

    #region Input Actions & Water Click Flow

    // Kiểm tra xem vị trí có phải là mặt nước hợp lệ để câu không
    public bool IsWaterAtPosition(Vector2 worldPosition, out FishingSpotData spotData)
    {
        spotData = null;
        if (waterDetector != null)
        {
            return waterDetector.IsInWater(worldPosition, out spotData);
        }
        return true; // Fallback nếu chưa cấu hình detector
    }

    // [Click lần 1]: Người chơi chọn cần câu và click theo hướng muốn câu -> Quay mặt nhân vật và nạp lực (Charging)
    public bool TryStartFishingAtWater(Vector2 targetWaterPos, FishingRodData rodData = null)
    {
        return StartFishingTowards(targetWaterPos, rodData);
    }

    // Bắt đầu nạp lực câu cá hướng về vị trí click chuột
    public bool StartFishingTowards(Vector2 targetWorldPos, FishingRodData rodData = null)
    {
        if (CurrentState != FishingState.Idle) return false;

        ResolveDependencies();

        activeRodData = rodData != null ? rodData : defaultRodData;

        Vector2 playerPos = playerMovement != null ? (Vector2)playerMovement.transform.position : (Vector2)transform.position;
        Vector2 dir = targetWorldPos - playerPos;
        if (dir.sqrMagnitude < 0.0001f)
        {
            dir = playerMovement != null ? playerMovement.FacingDirection : Vector2.down;
        }
        else
        {
            dir = dir.normalized;
        }

        // Xoay hướng nhân vật về phía điểm click
        if (playerMovement != null)
        {
            playerMovement.SetFacingDirection(dir);
        }

        // Chuyển trạng thái sang tích lực (Charging)
        StateMachine.ChangeState(FishingState.Charging);

        if (powerBarUI != null && playerMovement != null)
        {
            powerBarUI.Show(playerMovement.transform);
        }

        if (castingController != null)
        {
            castingController.StartCharging(activeRodData, dir);
        }

        return true;
    }

    // Bắt đầu nạp lực câu cá chuẩn (fallback theo hướng mặt hiện tại)
    public bool StartChargingCast(FishingRodData rodData = null)
    {
        if (CurrentState != FishingState.Idle) return false;

        ResolveDependencies();

        activeRodData = rodData != null ? rodData : defaultRodData;
        Vector2 facingDir = playerMovement != null ? playerMovement.FacingDirection : Vector2.down;

        StateMachine.ChangeState(FishingState.Charging);

        if (powerBarUI != null && playerMovement != null)
        {
            powerBarUI.Show(playerMovement.transform);
        }

        if (castingController != null)
        {
            castingController.StartCharging(activeRodData, facingDir);
        }

        return true;
    }

    // [Click lần 2]: Người chơi click lần nữa để chốt lực -> Quăng cần và ẩn thanh lực đi, đợi 1s mở Minigame
    public void ReleaseCast()
    {
        if (CurrentState != FishingState.Charging) return;

        if (powerBarUI != null)
        {
            powerBarUI.Hide();
        }

        StateMachine.ChangeState(FishingState.Casting);

        Vector2 playerPos = playerMovement != null ? (Vector2)playerMovement.transform.position : (Vector2)transform.position;
        Vector2 facingDir = playerMovement != null ? playerMovement.FacingDirection : Vector2.down;

        if (castingController != null)
        {
            castingController.ReleaseCast(playerPos, facingDir);
        }
        else
        {
            HandleCastCompleted(true, currentSpotData);
        }
    }

    // Người chơi bấm nút tương tác trong lúc đang thả phao / cá cắn câu
    public void OnInteractAction()
    {
        if (CurrentState == FishingState.FishBite)
        {
            HookFish();
        }
        else if (CurrentState == FishingState.WaitingForBite)
        {
            CancelFishing("Thu cần sớm.");
        }
    }

    #endregion

    #region State Transition Handlers

    private void HandleStateChanged(FishingState prevState, FishingState newState)
    {
        OnFishingStateChanged?.Invoke(newState);

        switch (newState)
        {
            case FishingState.Idle:
                if (castingController != null) castingController.RetrieveBobber();
                if (powerBarUI != null) powerBarUI.Hide();
                if (biteIndicatorUI != null) biteIndicatorUI.Hide();
                // [SFX-HOOK] Ensure reel loop is stopped when returning to Idle.
                SFXManager.Instance?.StopLoop(SFXId.Reel, minigame);
                break;

            // Khi màn hình Fishing (UIManager) còn mở, việc về Idle do NotifyFishingScreenClosed đảm nhận
            // để khớp đúng lúc FishingResultUI đóng; chỉ dùng hẹn giờ khi không có màn hình (vd. phao rơi ngoài nước).
            case FishingState.Failed:
                SFXManager.Instance?.StopLoop(SFXId.Reel, minigame);
                if (!IsFishingScreenOpen()) StartCoroutine(DelayedResetToIdle(1.5f));
                break;

            case FishingState.Success:
                SFXManager.Instance?.StopLoop(SFXId.Reel, minigame);
                if (!IsFishingScreenOpen()) StartCoroutine(DelayedResetToIdle(2.0f));
                break;
        }
    }

    private static bool IsFishingScreenOpen()
    {
        return BlitzyUI.UIManager.Instance != null &&
               BlitzyUI.UIManager.Instance.GetScreen(BlitzyUI.ScreenIds.Fishing) != null;
    }

    // FishingScreen gọi khi màn hình đóng sau khi đã có kết quả: đưa controller về Idle để mở khóa di chuyển
    public void NotifyFishingScreenClosed()
    {
        if (CurrentState == FishingState.Success || CurrentState == FishingState.Failed)
        {
            StateMachine.ResetToIdle();
        }
    }

    private void HandlePowerChanged(float power)
    {
        if (powerBarUI != null && CurrentState == FishingState.Charging)
        {
            powerBarUI.SetPower(power);
        }
    }

    private void HandleCastCompleted(bool inWater, FishingSpotData spotData)
    {
        if (!inWater)
        {
            Debug.Log("[FishingController] Phao rơi ngoài vùng nước!");
            StateMachine.ChangeState(FishingState.Failed);
            if (castingController != null) castingController.RetrieveBobber();
            return;
        }

        currentSpotData = spotData;

        // Chọn loài cá cho lượt câu này
        if (fishSpawner != null)
        {
            targetFish = fishSpawner.SpawnFish(currentSpotData, activeRodData);
        }
        if (targetFish == null)
        {
            targetFish = fallbackFishData;
        }

        // Phao đã tiếp nước: chờ cá cắn trong khoảng [MinBiteWaitTime, MaxBiteWaitTime] của cần câu
        float minWait = activeRodData != null ? activeRodData.MinBiteWaitTime : 2f;
        float maxWait = activeRodData != null ? activeRodData.MaxBiteWaitTime : 6f;
        biteTimer = UnityEngine.Random.Range(Mathf.Max(0.1f, minWait), Mathf.Max(minWait, maxWait));
        StateMachine.ChangeState(FishingState.WaitingForBite);
    }

    // Khởi động coroutine chờ mở minigame và giữ tham chiếu để CancelFishing có thể dừng nó
    private void BeginMinigameAfterDelay(float delay)
    {
        StopPendingMinigameRoutine();
        pendingMinigameRoutine = StartCoroutine(StartMinigameAfterDelayRoutine(delay));
    }

    // Dừng coroutine chờ mở minigame (nếu đang chạy)
    private void StopPendingMinigameRoutine()
    {
        if (pendingMinigameRoutine != null)
        {
            StopCoroutine(pendingMinigameRoutine);
            pendingMinigameRoutine = null;
        }
    }

    // Luồng: Đợi 1 giây rồi khởi động Minigame câu cá
    private IEnumerator StartMinigameAfterDelayRoutine(float delay)
    {
        Debug.Log($"<color=#00D2FF>[FishingController] Quăng cần vào mặt nước... Đợi {delay}s để mở Minigame!</color>");
        yield return new WaitForSeconds(delay);
        pendingMinigameRoutine = null;

        // Lượt câu đã bị hủy/reset trong lúc chờ -> không mở minigame nữa
        if (CurrentState == FishingState.Idle) yield break;

        if (targetFish == null && fishSpawner != null)
        {
            targetFish = fishSpawner.SpawnFish(currentSpotData, activeRodData);
        }
        if (targetFish == null)
        {
            targetFish = fallbackFishData;
        }

        if (BlitzyUI.UIManager.Instance != null)
        {
            StateMachine.ChangeState(FishingState.Reeling);
            var data = new BlitzyUI.Screen.Data();
            data.Add("fish", targetFish);
            data.Add("rod", activeRodData);
            BlitzyUI.UIManager.Instance.QueuePush(BlitzyUI.ScreenIds.Fishing, data);
        }
        else
        {
            if (minigame == null)
            {
                minigame = GetComponentInChildren<FishingMinigame>(true);
                if (minigame == null) minigame = FindAnyObjectByType<FishingMinigame>(FindObjectsInactive.Include);
            }

            if (minigame != null)
            {
                minigame.OnMinigameFinished -= HandleMinigameFinished;
                minigame.OnMinigameFinished += HandleMinigameFinished;
                StateMachine.ChangeState(FishingState.Reeling);
                minigame.StartMinigame(targetFish, activeRodData);
            }
            else
            {
                Debug.LogWarning("[FishingController] Không tìm thấy FishingMinigame component! Tự động bắt cá fallback.");
                ItemData rewardItem = targetFish != null ? targetFish.RewardItemData : fallbackFishItem;
                int exp = targetFish != null ? targetFish.ExpReward : 25;
                FishingResult fallbackResult = new FishingResult(targetFish, true, true, exp, rewardItem, 1);
                StateMachine.ChangeState(FishingState.Reeling);
                HandleMinigameFinished(fallbackResult);
            }
        }
    }

    private void UpdateWaitingForBite()
    {
        biteTimer -= Time.deltaTime;
        if (biteTimer <= 0f)
        {
            TriggerFishBite();
        }
    }

    private void TriggerFishBite()
    {
        StateMachine.ChangeState(FishingState.FishBite);

        reactionTimer = activeRodData != null ? activeRodData.HookReactionWindow : 1.2f;

        FishingBobber bobber = castingController != null ? castingController.GetBobber() : null;
        if (bobber != null)
        {
            bobber.PlayBiteNibbleAnimation();
            if (biteIndicatorUI != null)
            {
                biteIndicatorUI.Show(bobber.transform.position);
            }
        }
        else if (playerMovement != null && biteIndicatorUI != null)
        {
            biteIndicatorUI.Show(playerMovement.transform.position);
        }
    }

    private void UpdateFishBiteReaction()
    {
        reactionTimer -= Time.deltaTime;
        if (reactionTimer <= 0f)
        {
            // Giật cần trễ: cá chạy mất -> thất bại, tự về Idle sau 1.5s (DelayedResetToIdle)
            if (biteIndicatorUI != null) biteIndicatorUI.Hide();
            if (castingController != null) castingController.RetrieveBobber();
            StateMachine.ChangeState(FishingState.Failed);
            // [SFX-HOOK] Play fish escape sound when bite reaction window expires.
            SFXManager.Instance?.PlayLocal(SFXId.FishEscape);
            Debug.Log("[FishingController] Giật cần quá trễ, cá đã chạy mất!");

            // Chỉ dùng FishingResultUI độc lập khi không có UIManager
            // (khi có UIManager, resultUI nằm trong FishingScreen đang ẩn và không hiển thị được)
            if (resultUI != null && BlitzyUI.UIManager.Instance == null)
            {
                resultUI.ShowResult(FishingResult.CreateFailed());
            }
        }
    }

    private void HookFish()
    {
        if (biteIndicatorUI != null) biteIndicatorUI.Hide();
        StateMachine.ChangeState(FishingState.Hooked);
        // [SFX-HOOK] Play hook sound when fish is successfully hooked.
        SFXManager.Instance?.PlayLocal(SFXId.Hook);
        BeginMinigameAfterDelay(hookToMinigameDelay);
    }

    // Phương thức kiểm thử nhanh
    public void TriggerQuickFishingTest()
    {
        if (CurrentState != FishingState.Idle) return;
        StateMachine.ChangeState(FishingState.Casting);
        BeginMinigameAfterDelay(1.0f);
    }

    // Controller nghe kết quả từ 2 nguồn (minigame.OnMinigameFinished và FishingScreen.OnAnyFishingFinished),
    // có thể cùng trỏ một minigame -> chỉ xử lý khi đang Reeling để không trao thưởng 2 lần.
    private void HandleMinigameFinished(FishingResult result)
    {
        if (result == null || CurrentState != FishingState.Reeling) return;

        if (castingController != null) castingController.RetrieveBobber();

        if (result.IsSuccess)
        {
            StateMachine.ChangeState(FishingState.Success);
            AwardRewards(result);
        }
        else
        {
            StateMachine.ChangeState(FishingState.Failed);
            // [SFX-HOOK] Play fish escape sound when minigame fails.
            SFXManager.Instance?.PlayLocal(SFXId.FishEscape);
        }

        if (resultUI != null && BlitzyUI.UIManager.Instance == null)
        {
            resultUI.ShowResult(result);
        }

        OnFishingFinished?.Invoke(result);
    }

    private void AwardRewards(FishingResult result)
    {
        if (result == null || !result.IsSuccess) return;
        // [SFX-HOOK] Play fish caught fanfare once when rewards are awarded.
        SFXManager.Instance?.PlayLocal(SFXId.FishCaught);

        Inventory localNetInv = PlayerNetworkAvatar.GetLocalPlayerInventory();
        if (localNetInv != null)
        {
            inventory = localNetInv;
        }
        else if (inventory == null || !inventory.isActiveAndEnabled)
        {
            inventory = Inventory.Instance ?? FindAnyObjectByType<Inventory>(FindObjectsInactive.Include);
        }

        ItemData itemToGive = result.RewardItem;
        if (itemToGive == null && result.CaughtFish != null)
        {
            itemToGive = result.CaughtFish.RewardItemData;
        }
        if (itemToGive == null)
        {
            itemToGive = fallbackFishItem;
        }

        int quantity = Mathf.Max(0, result.Quantity);

        // 1. Thêm tối đa phần chứa được vào Inventory / Hotbar; chỉ phần dư mới rơi ra đất
        if (itemToGive != null && quantity > 0)
        {
            int remaining = inventory != null ? inventory.AddItem(itemToGive, quantity) : quantity;
            int addedCount = quantity - remaining;

            if (addedCount > 0)
            {
                Debug.Log($"<color=#00FF66>[FishingController] Đã thêm {addedCount}x {itemToGive.ItemName} vào Inventory / Hotbar thành công!</color>");
                if (ActManager.instance != null)
                {
                    ActManager.instance.Action(QuestType.CatchFish);
                }
            }

            if (remaining > 0)
            {
                Debug.LogWarning($"[FishingController] Túi đồ không đủ chỗ ({addedCount}/{quantity} vào túi)! Đang drop {remaining}x {itemToGive.ItemName} ra đất cạnh nhân vật.");
                Vector3 dropOrigin = playerMovement != null
                    ? playerMovement.transform.position
                    : (PlayerNetworkAvatar.LocalInstance != null ? PlayerNetworkAvatar.LocalInstance.transform.position : transform.position);
                pendingOverflowRewards.Enqueue(new PendingOverflowReward
                {
                    item = itemToGive,
                    amount = remaining,
                    origin = dropOrigin
                });
                TryStartPendingOverflowReward();
            }
        }
        else
        {
            Debug.LogWarning($"[FishingController] Không thể thêm cá vào Inventory (ItemToGive={(itemToGive != null ? itemToGive.ItemName : "NULL")}, Quantity={quantity}).");
        }

        string fishName = result.CaughtFish != null ? result.CaughtFish.FishName : (itemToGive != null ? itemToGive.ItemName : "Cá");
        Debug.Log($"[FishingController] Câu thành công {fishName}! Nhận {result.EarnedExp} EXP. Perfect: {result.IsPerfect}");
    }

    private void TryStartPendingOverflowReward()
    {
        if (hasActiveOverflowReward || pendingOverflowRewards.Count == 0) return;

        activeOverflowReward = pendingOverflowRewards.Dequeue();
        hasActiveOverflowReward = true;
        nextOverflowRetryTime = 0f;
        TrySpawnPendingOverflowReward();
    }

    private void TrySpawnPendingOverflowReward()
    {
        if (!hasActiveOverflowReward) return;

        ItemDropSpawner spawner = itemDropSpawner != null ? itemDropSpawner : ItemDropSpawner.Instance;
        if (spawner == null)
        {
            nextOverflowRetryTime = Time.unscaledTime + OverflowRetryInterval;
            return;
        }

        bool dispatched = spawner.TrySpawnLocalPlayerDrop(
            activeOverflowReward.item,
            activeOverflowReward.amount,
            activeOverflowReward.origin,
            CropQuality.Normal,
            success =>
            {
                if (success)
                {
                    hasActiveOverflowReward = false;
                    TryStartPendingOverflowReward();
                    return;
                }

                nextOverflowRetryTime = Time.unscaledTime + OverflowRetryInterval;
            });

        if (!dispatched)
        {
            nextOverflowRetryTime = Time.unscaledTime + OverflowRetryInterval;
        }
    }

    private void HandleResultUIClosed()
    {
        if (CurrentState == FishingState.Success || CurrentState == FishingState.Failed)
        {
            StateMachine.ResetToIdle();
        }
    }

    private IEnumerator DelayedResetToIdle(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (CurrentState == FishingState.Success || CurrentState == FishingState.Failed)
        {
            StateMachine.ResetToIdle();
        }
    }

    // Hủy lượt câu hiện tại và đưa về Idle.
    // popScreen = false khi được gọi từ chính FishingScreen.OnPop (màn hình đang đóng rồi, tránh pop lồng nhau).
    public void CancelFishing(string reason = "", bool popScreen = true)
    {
        StopPendingMinigameRoutine();
        if (castingController != null) castingController.CancelCharging();
        if (minigame != null) minigame.StopMinigame();
        if (powerBarUI != null) powerBarUI.Hide();
        if (biteIndicatorUI != null) biteIndicatorUI.Hide();

        if (popScreen && BlitzyUI.UIManager.Instance != null && BlitzyUI.UIManager.Instance.GetScreen(BlitzyUI.ScreenIds.Fishing) != null)
        {
            BlitzyUI.UIManager.Instance.QueuePopTo(BlitzyUI.ScreenIds.Fishing, include: true);
        }

        StateMachine.ResetToIdle();
        Debug.Log($"[FishingController] Hủy câu cá: {reason}");
    }

    #endregion
}
