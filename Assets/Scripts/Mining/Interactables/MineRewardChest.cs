using System;
using System.Collections.Generic;
using UnityEngine;

// Rương thưởng trong hầm mỏ (sinh tại RewardChestPoint của tầng có MineFloorData.HasRewardChest).
// Click chuột phải để mở (qua InteractController, Layer 8: Interactable): rơi toàn bộ FixedRewards ra đất qua ItemDropSpawner.
// Mỗi tầng chỉ nhận một lần (lưu trong MineProgressService), quay lại bằng thang máy sẽ thấy rương đã mở.
[RequireComponent(typeof(Collider2D))]
public class MineRewardChest : MonoBehaviour, IInteractable
{
    [Header("Visual")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Sprite closedSprite;
    [SerializeField] private Sprite openSprite;

    [Header("Interaction")]
    [Tooltip("Khoảng cách tối đa từ Player tới rương để mở được.")]
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2f;

    [Tooltip("Độ lệch vị trí rơi vật phẩm so với tâm rương (rơi phía trước rương).")]
    [SerializeField] private Vector3 dropOffset = new Vector3(0f, -0.6f, 0f);

    private int floorNumber;
    private readonly List<MineRewardEntry> rewards = new List<MineRewardEntry>();
    private bool claimed;

    // Phát khi người chơi vừa mở rương thành công
    public event Action<MineRewardChest> OnClaimed;

    public bool IsClaimed => claimed;
    public int FloorNumber => floorNumber;
    public string InteractionPrompt => claimed ? "Rương trống" : "Mở Rương Thưởng";

    private void Awake()
    {
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
        UpdateVisual();
    }

    // MineMapGenerator gọi ngay sau khi Instantiate
    public void Initialize(int floor, IReadOnlyList<MineRewardEntry> fixedRewards)
    {
        floorNumber = floor;

        rewards.Clear();
        if (fixedRewards != null)
        {
            for (int i = 0; i < fixedRewards.Count; i++)
            {
                rewards.Add(fixedRewards[i]);
            }
        }

        claimed = MineProgressService.IsRewardClaimed(floorNumber);
        UpdateVisual();
    }

    public bool CanInteract(GameObject interactor)
    {
        if (claimed || interactor == null) return false;
        return Vector2.Distance(interactor.transform.position, transform.position) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        Claim();
    }

    private void Claim()
    {
        // Không có spawner thì chưa đánh dấu đã nhận, để người chơi không mất thưởng
        if (rewards.Count > 0 && ItemDropSpawner.Instance == null)
        {
            Debug.LogWarning("[MineRewardChest] Chưa có ItemDropSpawner trong Scene, không thể rơi phần thưởng!", this);
            return;
        }

        if (!MineProgressService.MarkRewardClaimed(floorNumber))
        {
            // Đã nhận ở lần trước (vd. trạng thái chưa kịp đồng bộ) -> chỉ cập nhật hình ảnh
            claimed = true;
            UpdateVisual();
            return;
        }

        claimed = true;
        UpdateVisual();

        // Rơi đồ qua hệ thống Drops (ItemDropSpawner) như mọi nguồn rơi khác
        List<ItemDropResult> drops = new List<ItemDropResult>(rewards.Count);
        foreach (MineRewardEntry entry in rewards)
        {
            if (entry.item == null || entry.amount <= 0) continue;
            drops.Add(new ItemDropResult(entry.item, entry.amount));
        }

        if (drops.Count > 0)
        {
            ItemDropSpawner.Instance.SpawnDrops(drops, transform.position + dropOffset);
        }

        MineSystem mineSystem = MineSystem.Instance;
        if (mineSystem != null && mineSystem.Session != null)
        {
            mineSystem.Session.rewardClaimedInCurrentFloor = true;
        }

        MineAudioFeedback audioFeedback = mineSystem != null ? mineSystem.GetComponent<MineAudioFeedback>() : null;
        if (audioFeedback == null) audioFeedback = FindAnyObjectByType<MineAudioFeedback>();
        if (audioFeedback != null) audioFeedback.PlayRewardClaimSfx();

        if (MineToastUI.Instance != null)
        {
            string message = drops.Count > 0 ? $"Nhận phần thưởng tầng {floorNumber}!" : "Rương trống rỗng...";
            MineToastUI.Instance.ShowToast(message, drops.Count > 0 ? MineToastType.Good : MineToastType.Info);
        }

        OnClaimed?.Invoke(this);
    }

    private void UpdateVisual()
    {
        if (spriteRenderer == null) return;

        Sprite target = claimed ? openSprite : closedSprite;
        if (target != null) spriteRenderer.sprite = target;
    }
}
