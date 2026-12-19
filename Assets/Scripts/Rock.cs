using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;

// Đại diện cho đá/tảng đá/quặng trong game có thể đập vỡ bằng Cuốc chim (Pickaxe).
// Hiện thực IDropSource để tự động kích hoạt rơi đá/quặng thông qua DropSystem khi bị đập vỡ.
public class Rock : MonoBehaviour, IDropSource
{
    [Header("Drop Configuration")]
    [Tooltip("Bảng tỉ lệ rơi vật phẩm khi đá bị đập vỡ.")]
    [SerializeField] private DropTable dropTable;

    [Header("Durability & Feedback")]
    [Tooltip("Maximum HP of this rock (default 100).")]
    [FormerlySerializedAs("maxHits")]
    [SerializeField, Min(1)] private int maxHp = 100;

    [Tooltip("Biên độ rung khi đập nhưng đá chưa vỡ.")]
    [SerializeField] private float shakeOffset = 0.08f;

    [Tooltip("Thời gian rung mỗi lần đập.")]
    [SerializeField] private float shakeDuration = 0.08f;

    public event Action<Rock> OnRockDamaged;
    public event Action<Rock> OnRockBroken;

    private int currentDamage = 0;
    private bool isBroken = false;
    private Coroutine shakeCoroutine;
    private Vector3 restPosition;
    private bool hasRestPosition = false;

    public bool IsBroken => isBroken;
    public int MaxHp => maxHp;
    public int CurrentHp => Mathf.Max(0, maxHp - currentDamage);

    // Cấu hình runtime cho đá/quặng sinh ra trong hầm mỏ
    public void Configure(DropTable overrideDropTable, int hp)
    {
        if (overrideDropTable != null)
        {
            dropTable = overrideDropTable;
        }

        maxHp = Mathf.Max(1, hp);
        currentDamage = 0;
        isBroken = false;
        restPosition = transform.position;
        hasRestPosition = true;
    }

    // Khởi tạo trạng thái khi load game (không kích hoạt rơi vật phẩm)
    public void Init(bool isDestroyed)
    {
        isBroken = isDestroyed;
        if (isDestroyed)
        {
            Destroy(gameObject);
        }
    }

    // Giữ nguyên chữ ký cũ để tương thích 100% với FarmInputController ở Main.unity
    public void Hit(GameObject player = null)
    {
        Hit(player, null, 1, 1);
    }

    // Trả về true nếu nhát đập này làm vỡ đá/quặng (tương thích chữ ký cũ)
    public bool Hit(GameObject player, ItemData tool, int toolLevel = 1, int damage = 1)
    {
        float luck = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.Luck) : 0f;
        float yieldBonus = CharacterStats.Instance != null ? CharacterStats.Instance.GetValue(StatType.MiningYieldBonus) : 0f;
        return Hit(player, tool, toolLevel, damage, luck, yieldBonus);
    }

    // Overload đầy đủ nhận trực tiếp Luck và MiningYieldBonus đã resolve từ MiningStatResolver
    public bool Hit(GameObject player, ItemData tool, int toolLevel, int damage, float luck, float yieldBonusChance)
    {
        // [MP-HOOK] In multiplayer, only the Server processes authoritative rock damage & drops.
        // BF-13: mine rocks live in this player's local area scene, so every player breaks them locally.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsServer &&
            !LocalAreaTransition.IsLocalAreaObject(gameObject)) return false;
        if (isBroken) return false;

        if (!hasRestPosition)
        {
            restPosition = transform.position;
            hasRestPosition = true;
        }

        currentDamage += Mathf.Max(1, damage);

        if (currentDamage < maxHp)
        {
            PlayHitShake();
            OnRockDamaged?.Invoke(this);
            return false;
        }

        isBroken = true;

        DropContext context = new DropContext(
            source: gameObject,
            player: player,
            tool: tool,
            toolLevel: Mathf.Max(1, toolLevel),
            dropMultiplier: 1f,
            luck: luck,
            yieldBonusChance: yieldBonusChance
        );

        DropSystem.TriggerDrop(this, context);
        
        ActManager.instance.Action(QuestType.BreakRock);

        OnRockBroken?.Invoke(this);
        // [SFX-HOOK] Play rock break sound once at the rock's position on final hit.
        SFXManager.Instance?.PlayWorld(SFXId.RockBreak, transform.position);
        Destroy(gameObject);
        return true;
    }

    // [MP-HOOK] Observers play the shake without applying damage or spawning drops.
    public void PlayHitShake()
    {
        if (!hasRestPosition)
        {
            restPosition = transform.position;
            hasRestPosition = true;
        }

        if (shakeCoroutine != null)
        {
            StopCoroutine(shakeCoroutine);
            transform.position = restPosition;
        }

        shakeCoroutine = StartCoroutine(ShakeRoutine());
    }

    private IEnumerator ShakeRoutine()
    {
        float half = Mathf.Max(0.02f, shakeDuration * 0.5f);
        transform.position = restPosition + new Vector3(shakeOffset, 0f, 0f);
        yield return new WaitForSeconds(half);
        transform.position = restPosition - new Vector3(shakeOffset, 0f, 0f);
        yield return new WaitForSeconds(half);
        transform.position = restPosition;
        shakeCoroutine = null;
    }

    #region IDropSource Implementation

    public DropTable GetDropTable()
    {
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
}
