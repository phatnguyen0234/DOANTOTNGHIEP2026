using UnityEngine;

// Điểm đánh dấu vị trí spawn đặt sẵn trong Mine Map Prefab.
// Không lưu trực tiếp Transform vào ScriptableObject; MineMapInstance sẽ thu thập runtime từ Prefab.
public class MineSpawnPoint : MonoBehaviour
{
    [Tooltip("Loại điểm spawn (Entry, Exit, Rock, Ore, Enemy, RewardChest).")]
    [SerializeField] private MineSpawnPointType pointType = MineSpawnPointType.Rock;

    [Tooltip("Đánh dấu điểm bắt buộc ưu tiên khi sinh bản đồ.")]
    [SerializeField] private bool isRequired = false;

    [Tooltip("Bán kính vẽ Gizmo SafeZone tham khảo (chỉ hiển thị khi là Entry).")]
    [SerializeField, Min(0.5f)] private float previewSafeZoneRadius = 2.5f;

    public MineSpawnPointType PointType => pointType;
    public bool IsRequired => isRequired;

    public void Configure(MineSpawnPointType type, bool required = false, float safeZonePreview = 2.5f)
    {
        pointType = type;
        isRequired = required;
        previewSafeZoneRadius = Mathf.Max(0.5f, safeZonePreview);
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = GetGizmoColor(0.55f);
        Gizmos.DrawCube(transform.position, new Vector3(0.8f, 0.8f, 0.05f));

        Gizmos.color = GetGizmoColor(1f);
        Gizmos.DrawWireCube(transform.position, new Vector3(0.85f, 0.85f, 0.05f));
    }

    private void OnDrawGizmosSelected()
    {
        if (pointType == MineSpawnPointType.Entry)
        {
            Gizmos.color = new Color(0.2f, 1f, 0.4f, 0.85f);
            Gizmos.DrawWireSphere(transform.position, previewSafeZoneRadius);
        }
    }

    private Color GetGizmoColor(float alpha)
    {
        return pointType switch
        {
            MineSpawnPointType.Entry => new Color(0.2f, 0.95f, 0.35f, alpha),
            MineSpawnPointType.Exit => new Color(0.2f, 0.65f, 1f, alpha),
            MineSpawnPointType.Rock => new Color(0.65f, 0.65f, 0.65f, alpha),
            MineSpawnPointType.Ore => new Color(1f, 0.7f, 0.15f, alpha),
            MineSpawnPointType.Enemy => new Color(0.95f, 0.25f, 0.25f, alpha),
            MineSpawnPointType.RewardChest => new Color(0.75f, 0.35f, 1f, alpha),
            _ => new Color(1f, 1f, 1f, alpha)
        };
    }
}
