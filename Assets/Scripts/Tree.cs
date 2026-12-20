using System.Collections;
using Unity.Netcode;
using UnityEngine;

// Đại diện cho một cây trong game có thể bị chặt bằng Rìu.
// Hiện thực IDropSource để tự động kích hoạt rơi gỗ và hạt giống thông qua DropSystem khi bị đốn hạ.
public class Tree : MonoBehaviour, IDropSource
{
    [Header("Drop Configuration")]
    [Tooltip("Bảng tỉ lệ rơi vật phẩm khi cây bị chặt đổ.")]
    [SerializeField] private DropTable dropTable;

    [Header("Chopping Settings")]
    [Tooltip("Maximum HP of this tree (default 100).")]
    [SerializeField, Min(1)] private int maxHp = 100;

    [Tooltip("Hiệu ứng hạt lá rụng khi bị chặt (tùy chọn).")]
    [SerializeField] private ParticleSystem leafParticles;
    public string treeId;

    public int currentDamage = 0;
    private bool isFelled = false;
    private Coroutine shakeCoroutine;
    private Vector3 restPosition;
    private bool hasRestPosition;

    public int MaxHp => maxHp;
    public int CurrentHp => Mathf.Max(0, maxHp - currentDamage);
    public bool IsFelled => isFelled;

    public void Init(int damage, bool isFelled, bool playFellFeedback = false)
    {
        currentDamage = damage;
        this.isFelled = isFelled;
        if (isFelled)
        {
            if (playFellFeedback)
            {
                PlayHitFeedback();
                Destroy(gameObject, 0.1f);
            }
            else
            {
                Destroy(gameObject);
            }
        }
    }

    // Xử lý khi cây nhận một nhát chém từ Rìu
    public void Hit(GameObject player = null, int damage = 35)
    {
        // [MP-HOOK] In multiplayer, only the Server processes authoritative tree damage & drops.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsServer) return;
        if (isFelled) return;

        currentDamage += Mathf.Max(1, damage);
        PlayHitFeedback();

        // Nếu đã đủ sát thương -> Đốn hạ cây và kích hoạt rơi vật phẩm
        if (currentDamage >= maxHp)
        {
            FellTree(player);
        }
    }

    // [MP-HOOK] Shared visual feedback for both Server and Clients.
    public void PlayHitFeedback()
    {
        if (!hasRestPosition)
        {
            restPosition = transform.position;
            hasRestPosition = true;
        }

        if (leafParticles != null)
        {
            leafParticles.Play();
        }

        if (shakeCoroutine != null)
        {
            StopCoroutine(shakeCoroutine);
        }
        shakeCoroutine = StartCoroutine(Shake());
    }

    private void FellTree(GameObject player)
    {
        isFelled = true;
        // [SFX-HOOK] Play tree fall sound once when tree enters felled state.
        SFXManager.Instance?.PlayWorld(SFXId.TreeFall, transform.position);

        // Xây dựng ngữ cảnh rơi
        DropContext context = new DropContext(
            source: gameObject,
            player: player,
            tool: null,
            toolLevel: 1,
            dropMultiplier: 1f,
            luck: 0f
        );
        
        // Kích hoạt hệ thống rơi vật phẩm
        DropSystem.TriggerDrop(this, context);

        ActManager.instance.Action(QuestType.ChopTree);
        // Hủy GameObject cây sau một khoảnh khắc nhỏ để hoàn tất frame
        Destroy(gameObject, 0.1f);
    }

    public IEnumerator Shake()
    {
        transform.position = restPosition + new Vector3(0.15f, 0f, 0f);
        yield return new WaitForSeconds(0.05f);
        transform.position = restPosition - new Vector3(0.15f, 0f, 0f);
        yield return new WaitForSeconds(0.05f);
        transform.position = restPosition;
    }

    #region IDropSource Implementation

    public DropTable GetDropTable()
    {
        if (dropTable == null)
        {
#if UNITY_EDITOR
            string[] guids = UnityEditor.AssetDatabase.FindAssets("DropTable_Tree t:DropTable");
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                dropTable = UnityEditor.AssetDatabase.LoadAssetAtPath<DropTable>(path);
            }
#endif
        }
        return dropTable;
    }

    public Vector3 GetDropPosition()
    {
        return hasRestPosition ? restPosition : transform.position;
    }

    public DropContext GetDropContext()
    {
        return new DropContext(gameObject, null, null, 1, 1f, 0f);
    }

    #endregion

#if UNITY_EDITOR
    private void Reset()
    {
        if (dropTable == null)
        {
            string[] guids = UnityEditor.AssetDatabase.FindAssets("DropTable_Tree t:DropTable");
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                dropTable = UnityEditor.AssetDatabase.LoadAssetAtPath<DropTable>(path);
            }
        }
    }
#endif
}
