using System.Collections;
using UnityEngine;

// Cầu thang lối xuống tầng tiếp theo trong hầm mỏ (Layer 8: Interactable).
// Có hiệu ứng pop-scale khi xuất hiện và cờ isUsed chống spam click chuyển tầng 2 lần.
[RequireComponent(typeof(Collider2D))]
public class MineExitLadder : MonoBehaviour, IInteractable
{
    [Header("Interaction")]
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.5f;

    [Header("Spawn Feedback")]
    [SerializeField, Min(0.05f)] private float popDuration = 0.22f;

    private bool isUsed = false;
    private Coroutine popCoroutine;

    public string InteractionPrompt => "Xuống tầng tiếp theo";

    private void Start()
    {
        PlaySpawnAnimation();
    }

    public void PlaySpawnAnimation()
    {
        if (popCoroutine != null)
        {
            StopCoroutine(popCoroutine);
        }
        popCoroutine = StartCoroutine(PopScaleRoutine());
    }

    public bool CanInteract(GameObject interactor)
    {
        if (isUsed || interactor == null) return false;
        if (MineSystem.Instance == null || MineSystem.Instance.IsTransitioning) return false;
        return true;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;

        if (Vector2.Distance(interactor.transform.position, transform.position) > maxInteractDistance)
        {
            ShowFeedback("Hãy lại gần cầu thang hơn!", MineToastType.Warn, RanchFeedback.Warn);
            return;
        }

        isUsed = true;
        bool transitionStarted = MineSystem.Instance.RequestNextFloor();
        if (!transitionStarted)
        {
            isUsed = false;
            ShowFeedback("Đây đã là tầng cuối cùng của hầm mỏ!", MineToastType.Info, RanchFeedback.Warn);
        }
    }

    private void ShowFeedback(string message, MineToastType toastType, Color fallbackColor)
    {
        if (MineToastUI.Instance != null)
        {
            MineToastUI.Instance.ShowToast(message, toastType);
        }
        else
        {
            RanchFeedback.Text(transform.position, message, fallbackColor);
        }
    }

    private IEnumerator PopScaleRoutine()
    {
        Vector3 targetScale = transform.localScale;
        if (targetScale == Vector3.zero) targetScale = Vector3.one;

        Vector3 startScale = targetScale * 0.2f;
        Vector3 overshootScale = targetScale * 1.15f;

        float halfDuration = popDuration * 0.6f;
        float settleDuration = popDuration * 0.4f;

        float elapsed = 0f;
        while (elapsed < halfDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / halfDuration);
            transform.localScale = Vector3.Lerp(startScale, overshootScale, t);
            yield return null;
        }

        elapsed = 0f;
        while (elapsed < settleDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / settleDuration);
            transform.localScale = Vector3.Lerp(overshootScale, targetScale, t);
            yield return null;
        }

        transform.localScale = targetScale;
        popCoroutine = null;
    }
}
