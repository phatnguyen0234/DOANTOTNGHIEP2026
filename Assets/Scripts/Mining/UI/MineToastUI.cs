using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum MineToastType
{
    Info,
    Good,
    Warn
}

// Banner thông báo nổi xếp hàng (Queue) trong Scene Mine.unity.
// Đảm bảo nhiều thông báo liên tiếp (vào tầng mới, lối xuống mở, túi đầy, mở thang máy) không đè lên nhau.
// Chạy trước MineSystem (order 0) để Start() đăng ký OnFloorLoaded kịp trước khi MineSystem.Start() nạp tầng đầu.
[DefaultExecutionOrder(-50)]
public class MineToastUI : MonoBehaviour
{
    private struct ToastItem
    {
        public string Message;
        public MineToastType Type;
    }

    public static MineToastUI Instance { get; private set; }

    [Header("UI References")]
    [SerializeField] private CanvasGroup toastCanvasGroup;
    [SerializeField] private Image backgroundImage;
    [SerializeField] private TMP_Text messageText;

    [Header("Timing")]
    [SerializeField, Min(0.05f)] private float fadeInDuration = 0.2f;
    [SerializeField, Min(0.2f)] private float holdDuration = 1.8f;
    [SerializeField, Min(0.05f)] private float fadeOutDuration = 0.3f;

    private readonly Queue<ToastItem> queue = new Queue<ToastItem>();
    private Coroutine displayCoroutine;
    private string activeMessage;
    private MineSystem boundMineSystem;

    public void ConfigureReferences(CanvasGroup canvasGroup, Image background, TMP_Text text)
    {
        toastCanvasGroup = canvasGroup;
        backgroundImage = background;
        messageText = text;
    }

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        if (toastCanvasGroup != null)
        {
            toastCanvasGroup.alpha = 0f;
            toastCanvasGroup.blocksRaycasts = false;
            toastCanvasGroup.interactable = false;
        }
    }

    private void Start()
    {
        BindMineSystem();
    }

    private void OnDestroy()
    {
        UnbindMineSystem();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void ShowToast(string message, MineToastType type = MineToastType.Info)
    {
        if (string.IsNullOrWhiteSpace(message)) return;

        // Tránh lặp cùng 1 thông báo đang hiện hoặc đã nằm trong hàng đợi
        if (activeMessage == message) return;
        foreach (ToastItem item in queue)
        {
            if (item.Message == message) return;
        }

        queue.Enqueue(new ToastItem { Message = message, Type = type });

        if (displayCoroutine == null)
        {
            displayCoroutine = StartCoroutine(ProcessQueueRoutine());
        }
    }

    private void BindMineSystem()
    {
        boundMineSystem = MineSystem.Instance != null
            ? MineSystem.Instance
            : FindAnyObjectByType<MineSystem>();

        if (boundMineSystem != null)
        {
            boundMineSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundMineSystem.OnFloorLoaded += HandleFloorLoaded;
        }
    }

    private void UnbindMineSystem()
    {
        if (boundMineSystem != null)
        {
            boundMineSystem.OnFloorLoaded -= HandleFloorLoaded;
            boundMineSystem = null;
        }
    }

    private void HandleFloorLoaded(int floorNumber, MineFloorData floorData)
    {
        string mapName = floorData != null && floorData.MapData != null
            ? floorData.MapData.DisplayName
            : "Hầm Mỏ";

        ShowToast($"Tầng {floorNumber} – {mapName}", MineToastType.Info);
    }

    private IEnumerator ProcessQueueRoutine()
    {
        while (queue.Count > 0)
        {
            ToastItem next = queue.Dequeue();
            activeMessage = next.Message;

            if (messageText != null)
            {
                messageText.text = next.Message;
            }

            if (backgroundImage != null)
            {
                backgroundImage.color = GetBackgroundColor(next.Type);
            }

            yield return FadeAlpha(0f, 1f, fadeInDuration);
            yield return new WaitForSecondsRealtime(holdDuration);
            yield return FadeAlpha(1f, 0f, fadeOutDuration);

            activeMessage = null;
        }

        displayCoroutine = null;
    }

    private IEnumerator FadeAlpha(float from, float to, float duration)
    {
        if (toastCanvasGroup == null) yield break;

        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            toastCanvasGroup.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        toastCanvasGroup.alpha = to;
    }

    private static Color GetBackgroundColor(MineToastType type)
    {
        return type switch
        {
            MineToastType.Good => new Color(0.12f, 0.38f, 0.18f, 0.90f),
            MineToastType.Warn => new Color(0.55f, 0.18f, 0.14f, 0.92f),
            _ => new Color(0.10f, 0.12f, 0.18f, 0.88f)
        };
    }
}
