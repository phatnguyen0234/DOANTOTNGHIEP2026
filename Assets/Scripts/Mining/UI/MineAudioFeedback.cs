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

    private MineSystem boundSystem;
    private MineExitController boundExitController;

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
    }

    private void UnbindEvents()
    {
        if (boundSystem != null)
        {
            boundSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundSystem.OnFloorRockBroken -= HandleRockBroken;
            boundSystem = null;
        }

        if (boundExitController != null)
        {
            boundExitController.OnExitSpawned -= HandleExitSpawned;
            boundExitController = null;
        }
    }

    private void HandleFloorLoaded(int floor, MineFloorData data)
    {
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
}
