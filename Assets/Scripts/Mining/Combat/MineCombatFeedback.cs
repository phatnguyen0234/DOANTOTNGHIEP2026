using System.Collections;
using TMPro;
using UnityEngine;

// Phản hồi trực quan nhẹ cho chiến đấu hầm mỏ: chữ sát thương/hồi máu bay lên.
public static class MineCombatFeedback
{
    public static readonly Color EnemyDamageColor = new Color(1f, 0.90f, 0.35f, 1f);
    public static readonly Color CritDamageColor = new Color(1f, 0.48f, 0.16f, 1f);
    public static readonly Color PlayerDamageColor = new Color(1f, 0.32f, 0.32f, 1f);
    public static readonly Color HealColor = new Color(0.45f, 1f, 0.55f, 1f);

    public static void ShowDamagePopup(Vector3 worldPos, int amount, bool isPlayerDamage, bool isCritical = false)
    {
        if (amount <= 0) return;

        string text = isCritical && !isPlayerDamage ? $"-{amount}!" : $"-{amount}";
        Color color = isPlayerDamage
            ? PlayerDamageColor
            : (isCritical ? CritDamageColor : EnemyDamageColor);
        float size = isPlayerDamage ? 3.8f : (isCritical ? 4.5f : 3.4f);
        SpawnFloatingText(worldPos, text, color, size);
    }

    public static void ShowHealPopup(Vector3 worldPos, int amount)
    {
        if (amount <= 0) return;
        SpawnFloatingText(worldPos, $"+{amount}", HealColor, 3.4f);
    }

    private static void SpawnFloatingText(Vector3 worldPos, string content, Color color, float fontSize)
    {
        if (!Application.isPlaying) return;

        GameObject go = new GameObject("MineCombatPopup");
        Vector3 jitter = new Vector3(Random.Range(-0.22f, 0.22f), 0.75f, 0f);
        go.transform.position = worldPos + jitter;

        TextMeshPro tmp = go.AddComponent<TextMeshPro>();
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.outlineWidth = 0.28f;
        tmp.outlineColor = new Color32(20, 14, 14, 255);
        tmp.rectTransform.sizeDelta = new Vector2(4f, 1.5f);
        tmp.sortingOrder = 520;

        MineCombatPopupMover mover = go.AddComponent<MineCombatPopupMover>();
        mover.Play(tmp);
    }
}

public class MineCombatPopupMover : MonoBehaviour
{
    public void Play(TextMeshPro tmp)
    {
        StartCoroutine(RunRoutine(tmp));
    }

    private IEnumerator RunRoutine(TextMeshPro tmp)
    {
        Vector3 start = transform.position;
        Color color = tmp.color;
        const float duration = 0.65f;

        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float k = Mathf.Clamp01(t / duration);
            float easeOut = 1f - (1f - k) * (1f - k);
            transform.position = start + new Vector3(0f, 0.75f * easeOut, 0f);
            color.a = k < 0.55f ? 1f : 1f - (k - 0.55f) / 0.45f;
            tmp.color = color;
            yield return null;
        }

        Destroy(gameObject);
    }
}
