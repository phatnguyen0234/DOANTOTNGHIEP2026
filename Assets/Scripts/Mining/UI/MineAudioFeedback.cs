using System.Collections.Generic;
using UnityEngine;

// Thành phần phản hồi âm thanh nhẹ (tùy chọn AudioClip) cho các sự kiện trong Mine.unity.
// Khi chưa gán AudioClip sẽ bỏ qua im lặng không báo lỗi.
// Chạy trước MineSystem (order 0) để Start() đăng ký OnFloorLoaded kịp trước khi MineSystem.Start() nạp tầng đầu.
[DefaultExecutionOrder(-50)]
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
    private readonly List<Rock> boundFloorRocks = new List<Rock>();
    private readonly List<MineEnemy> boundFloorEnemies = new List<MineEnemy>();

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
            boundSystem.OnPlayerKnockedOut -= HandlePlayerKnockedOut;
            boundSystem.OnPlayerKnockedOut += HandlePlayerKnockedOut;
            boundExitController = boundSystem.ExitController;

            // Tầng đầu có thể đã được nạp trước khi component này Start -> gắn ngay vào tầng hiện tại
            BindFloorObjects(boundSystem.CurrentMapResult);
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
        UnbindFloorObjects();

        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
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

    // Đăng ký trực tiếp vào từng đá/quái của tầng hiện tại để phát SFX phá đá và quái chết.
    private void BindFloorObjects(MineGeneratedMapResult mapResult)
    {
        UnbindFloorObjects();
        if (mapResult == null) return;

        if (mapResult.SpawnedRocks != null)
        {
            for (int i = 0; i < mapResult.SpawnedRocks.Count; i++)
            {
                Rock rock = mapResult.SpawnedRocks[i];
                if (rock == null || rock.IsBroken) continue;
                rock.OnRockBroken += HandleRockBroken;
                boundFloorRocks.Add(rock);
            }
        }

        if (mapResult.SpawnedEnemies != null)
        {
            for (int i = 0; i < mapResult.SpawnedEnemies.Count; i++)
            {
                MineEnemy enemy = mapResult.SpawnedEnemies[i];
                if (enemy == null || enemy.IsDead) continue;
                enemy.OnDied += HandleEnemyDied;
                boundFloorEnemies.Add(enemy);
            }
        }
    }

    private void UnbindFloorObjects()
    {
        for (int i = 0; i < boundFloorRocks.Count; i++)
        {
            if (boundFloorRocks[i] != null)
            {
                boundFloorRocks[i].OnRockBroken -= HandleRockBroken;
            }
        }
        boundFloorRocks.Clear();

        for (int i = 0; i < boundFloorEnemies.Count; i++)
        {
            if (boundFloorEnemies[i] != null)
            {
                boundFloorEnemies[i].OnDied -= HandleEnemyDied;
            }
        }
        boundFloorEnemies.Clear();
    }

    private void HandleFloorLoaded(int floor, MineFloorData data)
    {
        TryBindPlayerHealth();
        BindFloorObjects(boundSystem != null ? boundSystem.CurrentMapResult : null);
        PlayClip(floorLoadedClip);
    }

    private void HandleRockBroken(Rock rock)
    {
        if (rock != null)
        {
            rock.OnRockBroken -= HandleRockBroken;
            boundFloorRocks.Remove(rock);
        }
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for RockBreak.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.RockBreak)) PlayClip(rockBreakClip);
    }

    private void HandleExitSpawned(Vector3 pos)
    {
        PlayClip(exitSpawnClip);
    }

    private void HandleAttackPerformed(ItemData weapon, Vector2 dir)
    {
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for SwordSwing.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.SwordSwing)) PlayClip(swordSwingClip);
    }

    private void HandleTargetHit(IDamageable target, DamageInfo info)
    {
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for EnemyHit.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.EnemyHit)) PlayClip(enemyHitClip);
    }

    private void HandleEnemyDied(MineEnemy enemy, Vector3 pos)
    {
        if (enemy != null)
        {
            enemy.OnDied -= HandleEnemyDied;
            boundFloorEnemies.Remove(enemy);
        }
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for EnemyDie.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.EnemyDie)) PlayClip(enemyDieClip);
    }

    private void HandlePlayerDamaged(DamageInfo info)
    {
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for PlayerHurt.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.PlayerHurt)) PlayClip(playerHurtClip);
    }

    private void HandlePlayerKnockedOut(string reason)
    {
        // [SFX-HOOK] Avoid duplicate playback only when SFXManager has a ready clip for Knockout.
        if (SFXManager.Instance == null || !SFXManager.Instance.HasClip(SFXId.Knockout)) PlayClip(knockoutClip);
    }
}
