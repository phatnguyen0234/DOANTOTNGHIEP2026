using System.Collections;
using UnityEngine;

// Hiệu ứng vệt chém cận chiến nhẹ (tự tạo sprite hình lưỡi liềm nếu chưa gán sprite tùy chỉnh).
[RequireComponent(typeof(SpriteRenderer))]
public class MineSlashEffect : MonoBehaviour
{
    private static Sprite cachedArcSprite;

    [SerializeField, Min(0.05f)] private float duration = 0.16f;
    [SerializeField] private Vector3 startScale = new Vector3(0.75f, 0.75f, 1f);
    [SerializeField] private Vector3 endScale = new Vector3(1.25f, 1.15f, 1f);

    private SpriteRenderer spriteRenderer;

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        if (spriteRenderer.sprite == null)
        {
            spriteRenderer.sprite = GetOrCreateArcSprite();
        }
        spriteRenderer.sortingOrder = 25;
    }

    public void Play(Vector2 direction, Color tint, float scaleMultiplier = 1f)
    {
        if (spriteRenderer == null)
        {
            spriteRenderer = GetComponent<SpriteRenderer>();
        }
        if (spriteRenderer.sprite == null)
        {
            spriteRenderer.sprite = GetOrCreateArcSprite();
        }

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);
        spriteRenderer.color = tint;

        StartCoroutine(AnimateRoutine(tint, Mathf.Max(0.4f, scaleMultiplier)));
    }

    private IEnumerator AnimateRoutine(Color tint, float scaleMultiplier)
    {
        Vector3 fromScale = startScale * scaleMultiplier;
        Vector3 toScale = endScale * scaleMultiplier;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            transform.localScale = Vector3.Lerp(fromScale, toScale, t);

            Color c = tint;
            c.a = Mathf.Lerp(tint.a, 0f, t * t);
            spriteRenderer.color = c;
            yield return null;
        }

        Destroy(gameObject);
    }

    public static Sprite GetOrCreateArcSprite()
    {
        if (cachedArcSprite != null) return cachedArcSprite;

        const int size = 32;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };

        Vector2 center = new Vector2(size * 0.35f, size * 0.5f);
        float outerR = size * 0.52f;
        float innerR = size * 0.30f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - center;
                float dist = p.magnitude;
                float angle = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;

                bool inArc = dist >= innerR && dist <= outerR && Mathf.Abs(angle) <= 68f;
                if (inArc)
                {
                    float edgeFade = 1f - Mathf.Clamp01(Mathf.Abs(angle) / 68f);
                    float thicknessPeak = 1f - Mathf.Abs((dist - (innerR + outerR) * 0.5f) / ((outerR - innerR) * 0.5f));
                    float alpha = Mathf.Clamp01(0.35f + 0.65f * edgeFade * (0.4f + 0.6f * thicknessPeak));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        cachedArcSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.35f, 0.5f), 20f);
        return cachedArcSprite;
    }
}
