using UnityEngine;

// Struct truyền tải ngữ cảnh runtime khi phát sinh sự kiện rơi vật phẩm.
// Cho phép tính toán các hiệu ứng biến thiên như cấp công cụ, chỉ số may mắn (Luck dạng thập phân, vd 0.05 = +5%),
// cơ hội nhận thêm sản lượng (yieldBonusChance) và hệ số nhân sản lượng (dropMultiplier).
public struct DropContext
{
    public GameObject source;
    public GameObject player;
    public ItemData tool;
    public int toolLevel;
    public float dropMultiplier;
    public float luck;
    public float yieldBonusChance;

    public DropContext(
        GameObject source = null,
        GameObject player = null,
        ItemData tool = null,
        int toolLevel = 1,
        float dropMultiplier = 1f,
        float luck = 0f,
        float yieldBonusChance = 0f)
    {
        this.source = source;
        this.player = player;
        this.tool = tool;
        this.toolLevel = Mathf.Max(1, toolLevel);
        this.dropMultiplier = Mathf.Max(0.1f, dropMultiplier);
        this.luck = luck;
        this.yieldBonusChance = Mathf.Clamp01(yieldBonusChance);
    }

    public static DropContext Default => new DropContext(null, null, null, 1, 1f, 0f, 0f);
}

