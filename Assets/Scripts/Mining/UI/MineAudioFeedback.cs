using UnityEngine;

// Thành phần phản hồi âm thanh nhẹ (tùy chọn AudioClip) cho các sự kiện trong Mine.unity.
// Khi chưa gán AudioClip sẽ bỏ qua im lặng không báo lỗi.
public class MineAudioFeedback : MonoBehaviour
{
    [Header("Audio Source")]
    [SerializeField] private AudioSource audioSource;

    [Header("Optional Sound Effects")]
    [SerializeField] private AudioClip rockBreakClip;
    [SerializeField] private AudioClip exitSpawnClip;
    [SerializeField] private AudioClip floorLoadedClip;
    [SerializeField] private AudioClip rewardClaimClip;

    [Header("Optional Combat & Knockout SFX (Phase 4)")]
    [SerializeField] private AudioClip swordSwingClip;
    [SerializeField] private AudioClip enemyHitClip;
    [SerializeField] private AudioClip enemyDieClip;
    [SerializeField] private AudioClip playerHurtClip;
    [SerializeField] private AudioClip knockoutClip;

    private MineSystem boundSystem;
    private MineExitController boundExitController;
    private PlayerCombatController boundCombatController;
    private PlayerHealth boundPlayerHealth;

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }
        }
    }

    private void Start()
    {
        BindEvents();
    }

    private void OnDestroy()
    {
        UnbindEvents();
    }

    public void PlayRewardClaimSfx()
    {
        PlayClip(rewardClaimClip);
    }

    public void PlayClip(AudioClip clip)
    {
        if (clip == null || audioSource == null) return;
        audioSource.PlayOneShot(clip);
    }

    private void BindEvents()
    {
        boundSystem = MineSystem.Instance != null
            ? MineSystem.Instance
            : GetComponent<MineSystem>();

        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundSystem.OnFloorLoaded += HandleFloorLoaded;
            boundSystem.OnFloorRockBroken -= HandleRockBroken;
            boundSystem.OnFloorRockBroken += HandleRockBroken;
            boundSystem.OnFloorEnemyDied -= HandleEnemyDied;
            boundSystem.OnFloorEnemyDied += HandleEnemyDied;
            boundSystem.OnPlayerKnockedOut -= HandlePlayerKnockedOut;
            boundSystem.OnPlayerKnockedOut += HandlePlayerKnockedOut;
            boundExitController = boundSystem.ExitController;
        }

        if (boundExitController == null)
        {
            boundExitController = GetComponent<MineExitController>() ?? FindAnyObjectByType<MineExitController>();
        }

        if (boundExitController != null)
        {
            boundExitController.OnExitSpawned -= HandleExitSpawned;
            boundExitController.OnExitSpawned += HandleExitSpawned;
        }

        boundCombatController = GetComponent<PlayerCombatController>() ?? FindAnyObjectByType<PlayerCombatController>();
        if (boundCombatController != null)
        {
            boundCombatController.OnAttackPerformed -= HandleAttackPerformed;
            boundCombatController.OnAttackPerformed += HandleAttackPerformed;
            boundCombatController.OnTargetHit -= HandleTargetHit;
            boundCombatController.OnTargetHit += HandleTargetHit;
        }

        TryBindPlayerHealth();
    }

    private void UnbindEvents()
    {
        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundSystem.OnFloorRockBroken -= HandleRockBroken;
            boundSystem.OnFloorEnemyDied -= HandleEnemyDied;
            boundSystem.OnPlayerKnockedOut -= HandlePlayerKnockedOut;
            boundSystem = null;
        }

        if (boundExitController != null)
        {
            boundExitController.OnExitSpawned -= HandleExitSpawned;
            boundExitController = null;
        }

        if (boundCombatController != null)
        {
            boundCombatController.OnAttackPerformed -= HandleAttackPerformed;
            boundCombatController.OnTargetHit -= HandleTargetHit;
            boundCombatController = null;
        }

        if (boundPlayerHealth != null)
        {
            boundPlayerHealth.OnDamaged -= HandlePlayerDamaged;
            boundPlayerHealth = null;
        }
    }

    private void TryBindPlayerHealth()
    {
        if (boundPlayerHealth != null) return;
        boundPlayerHealth = PlayerHealth.Instance;
        if (boundPlayerHealth != null)
        {
            boundPlayerHealth.OnDamaged -= HandlePlayerDamaged;
            boundPlayerHealth.OnDamaged += HandlePlayerDamaged;
        }
    }

    private void HandleFloorLoaded(int floor, MineFloorData data)
    {
        TryBindPlayerHealth();
        PlayClip(floorLoadedClip);
    }

    private void HandleRockBroken(Rock rock)
    {
        PlayClip(rockBreakClip);
    }

    private void HandleExitSpawned(Vector3 pos)
    {
        PlayClip(exitSpawnClip);
    }

    private void HandleAttackPerformed(ItemData weapon, Vector2 dir)
    {
        PlayClip(swordSwingClip);
    }

    private void HandleTargetHit(IDamageable target, DamageInfo info)
    {
        PlayClip(enemyHitClip);
    }

    private void HandleEnemyDied(MineEnemy enemy, Vector3 pos)
    {
        PlayClip(enemyDieClip);
    }

    private void HandlePlayerDamaged(DamageInfo info)
    {
        PlayClip(playerHurtClip);
    }

    private void HandlePlayerKnockedOut(string reason)
    {
        PlayClip(knockoutClip);
    }
}
