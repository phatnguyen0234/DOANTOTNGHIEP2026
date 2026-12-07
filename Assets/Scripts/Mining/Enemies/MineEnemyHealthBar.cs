using UnityEngine;

// Thanh máu nhỏ World-space gắn trên đầu quái vật (ẩn khi đầy máu, tự hiện khi nhận sát thương).
public class MineEnemyHealthBar : MonoBehaviour
{
    private static Sprite whitePixelSprite;

    [SerializeField] private float width = 0.85f;
    [SerializeField] private float height = 0.11f;
    [SerializeField] private Vector3 localOffset = new Vector3(0f, 0.72f, 0f);
    [SerializeField] private Color backgroundColor = new Color(0.12f, 0.08f, 0.08f, 0.85f);
    [SerializeField] private Color fillColor = new Color(0.92f, 0.24f, 0.22f, 1f);

    private Transform barRoot;
    private Transform fillTransform;
    private bool isInitialized = false;

    private void Awake()
    {
        EnsureBuilt();
        SetVisible(false);
    }

    public void UpdateHealth(int currentHp, int maxHp)
    {
        EnsureBuilt();
        if (barRoot == null || fillTransform == null) return;

        if (currentHp <= 0 || currentHp >= maxHp || maxHp <= 0)
        {
            SetVisible(false);
            return;
        }

        SetVisible(true);
        float ratio = Mathf.Clamp01((float)currentHp / maxHp);
        float fillWidth = width * ratio;
        fillTransform.localScale = new Vector3(fillWidth, height * 0.72f, 1f);
        fillTransform.localPosition = new Vector3((fillWidth - width) * 0.5f, 0f, 0f);
    }

    public void SetVisible(bool visible)
    {
        if (barRoot != null && barRoot.gameObject.activeSelf != visible)
        {
            barRoot.gameObject.SetActive(visible);
        }
    }

    private void EnsureBuilt()
    {
        if (isInitialized) return;
        isInitialized = true;

        Sprite pixel = GetWhitePixelSprite();

        GameObject rootGo = new GameObject("MiniHealthBar");
        rootGo.transform.SetParent(transform, false);
        rootGo.transform.localPosition = localOffset;
        barRoot = rootGo.transform;

        GameObject bgGo = new GameObject("Background");
        bgGo.transform.SetParent(barRoot, false);
        bgGo.transform.localScale = new Vector3(width + 0.06f, height + 0.05f, 1f);
        SpriteRenderer bgSr = bgGo.AddComponent<SpriteRenderer>();
        bgSr.sprite = pixel;
        bgSr.color = backgroundColor;
        bgSr.sortingOrder = 40;

        GameObject fillGo = new GameObject("Fill");
        fillGo.transform.SetParent(barRoot, false);
        fillGo.transform.localScale = new Vector3(width, height * 0.72f, 1f);
        SpriteRenderer fillSr = fillGo.AddComponent<SpriteRenderer>();
        fillSr.sprite = pixel;
        fillSr.color = fillColor;
        fillSr.sortingOrder = 41;
        fillTransform = fillGo.transform;
    }

    private static Sprite GetWhitePixelSprite()
    {
        if (whitePixelSprite != null) return whitePixelSprite;

        Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point
        };
        tex.SetPixel(0, 0, Color.white);
        tex.Apply();
        whitePixelSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
        return whitePixelSprite;
    }
}
