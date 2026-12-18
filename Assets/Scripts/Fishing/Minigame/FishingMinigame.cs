using System;
using UnityEngine;

// Nhạc trưởng quản lý phiên Minigame câu cá
public class FishingMinigame : MonoBehaviour
{
    [Header("Sub-systems")]
    [Tooltip("Thành phần vật lý của thanh đỡ.")]
    [SerializeField] private FishingBarPhysics barPhysics;

    [Tooltip("Thành phần AI di chuyển của cá.")]
    [SerializeField] private FishMovementController fishMovement;

    [Tooltip("Thành phần tính toán thanh tiến độ.")]
    [SerializeField] private FishingProgress progress;

    [Tooltip("UI hiển thị Minigame.")]
    [SerializeField] private FishingMinigameUI minigameUI;

    [Header("Difficulty Tuning")]
    [Tooltip("Hệ số tốc độ tụt tiến độ theo FishData.Difficulty: x = cá dễ nhất (0), y = cá khó nhất (100).")]
    [SerializeField] private Vector2 difficultyLossMultiplier = new Vector2(0.8f, 1.4f);

    public bool IsActive { get; private set; } = false;
    public FishData CurrentFish { get; private set; }

    // Sự kiện kết thúc Minigame: (kết quả FishingResult)
    public event Action<FishingResult> OnMinigameFinished;

    private FishingRodData currentRod;

    private void Awake()
    {
        ResolveDependencies();
        gameObject.SetActive(false);
    }

    private void ResolveDependencies()
    {
        if (barPhysics == null) barPhysics = GetComponentInChildren<FishingBarPhysics>(true);
        if (fishMovement == null) fishMovement = GetComponentInChildren<FishMovementController>(true);
        if (progress == null) progress = GetComponentInChildren<FishingProgress>(true);
        if (minigameUI == null) minigameUI = GetComponentInChildren<FishingMinigameUI>(true);

        if (progress != null)
        {
            progress.OnCompleted -= HandleProgressCompleted;
            progress.OnCompleted += HandleProgressCompleted;
        }
    }

    private void OnDisable()
    {
        // [SFX-HOOK] Ensure reel loop always stops if minigame GameObject is disabled.
        SFXManager.Instance?.StopLoop(SFXId.Reel, this);
    }

    private void OnDestroy()
    {
        SFXManager.Instance?.StopLoop(SFXId.Reel, this);
        if (progress != null)
        {
            progress.OnCompleted -= HandleProgressCompleted;
        }
    }

    // Bắt đầu một ván Minigame với loài cá và cần câu chỉ định
    public void StartMinigame(FishData fish, FishingRodData rod)
    {
        ResolveDependencies();

        CurrentFish = fish;
        currentRod = rod;
        IsActive = true;

        gameObject.SetActive(true);

        float fishingPowerBonus = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.FishingPowerBonus) : 0f;
        float fishingControl = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.FishingControl) : 0f;

        float barMultiplier = (rod != null ? rod.BarSizeMultiplier : 1.0f) + fishingControl;
        float gainMult = (rod != null ? rod.ProgressGainMultiplier : 1.0f) + fishingPowerBonus;
        float lossRed = (rod != null ? rod.ProgressLossReduction : 1.0f) + fishingControl * 0.5f;

        // Cá khó làm thanh tiến độ tụt nhanh hơn (chia vào hệ số giảm tụt của cần câu/chỉ số)
        float difficulty01 = fish != null ? Mathf.Clamp01(fish.Difficulty / 100f) : 0.3f;
        lossRed /= Mathf.Max(0.1f, Mathf.Lerp(difficultyLossMultiplier.x, difficultyLossMultiplier.y, difficulty01));

        if (barPhysics != null) barPhysics.Initialize(barMultiplier);
        if (fishMovement != null) fishMovement.Initialize(fish);
        if (progress != null) progress.Initialize(gainMult, lossRed);

        if (minigameUI != null)
        {
            minigameUI.Show();
            float barHeight = barPhysics != null ? barPhysics.BarHeight : 0.2f;
            minigameUI.Setup(fish, barHeight);
        }
        // [SFX-HOOK] Start controlled reel loop during active fishing minigame.
        SFXManager.Instance?.StartLoop(SFXId.Reel, this);
    }

    private void Update()
    {
        if (!IsActive) return;

        float dt = Time.deltaTime;

        // 1. Cập nhật vị trí thanh đỡ theo chuyển động chuột (loại bỏ lực quán tính/trọng lực)
        if (barPhysics != null)
        {
            if (minigameUI != null && minigameUI.TryGetMouseNormalizedY(out float mouseNormY))
            {
                barPhysics.UpdateMousePosition(mouseNormY, dt);
            }
            else
            {
                float screenNormY = Mathf.Clamp01(Input.mousePosition.y / Mathf.Max(Screen.height, 1));
                barPhysics.UpdateMousePosition(screenNormY, dt);
            }
        }

        // 2. Cập nhật AI của cá
        if (fishMovement != null)
        {
            fishMovement.UpdateMovement(dt);
        }

        // 3. Kiểm tra va chạm thanh & cá
        float fishPos = fishMovement != null ? fishMovement.Position : 0.5f;
        bool isFishInside = barPhysics != null && barPhysics.IsFishInside(fishPos);

        // 4. Cập nhật tiến độ
        if (progress != null)
        {
            progress.UpdateProgress(isFishInside, dt);
        }

        // 5. Cập nhật hiển thị UI
        if (minigameUI != null)
        {
            float barPos = barPhysics != null ? barPhysics.Position : 0.1f;
            float barHeight = barPhysics != null ? barPhysics.BarHeight : 0.2f;
            float progVal = progress != null ? progress.Value : 0f;

            minigameUI.UpdateDisplay(barPos, barHeight, fishPos, progVal, isFishInside);
        }
    }

    private void HandleProgressCompleted(bool isSuccess, bool isPerfect)
    {
        if (!IsActive) return;
        IsActive = false;
        // [SFX-HOOK] Stop reel loop immediately when minigame completes.
        SFXManager.Instance?.StopLoop(SFXId.Reel, this);

        if (minigameUI != null)
        {
            minigameUI.Hide();
        }

        gameObject.SetActive(false);

        FishingResult result;
        if (isSuccess)
        {
            ItemData rewardItem = CurrentFish != null ? CurrentFish.RewardItemData : null;
            int exp = CurrentFish != null ? CurrentFish.ExpReward : 25;

            result = new FishingResult(
                CurrentFish,
                true,
                isPerfect,
                exp,
                rewardItem,
                1
            );
        }
        else
        {
            result = FishingResult.CreateFailed();
        }

        OnMinigameFinished?.Invoke(result);
    }

    public void StopMinigame()
    {
        IsActive = false;
        // [SFX-HOOK] Stop reel loop when minigame is cancelled or stopped.
        SFXManager.Instance?.StopLoop(SFXId.Reel, this);
        if (minigameUI != null) minigameUI.Hide();
        gameObject.SetActive(false);
    }
}
