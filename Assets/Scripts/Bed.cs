using System;
using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

// Giường ngủ kiểu Stardew Valley: bước lên giường -> hỏi có đi ngủ không.
// Y: khoá di chuyển, màn hình tối dần, tua tới sáng hôm sau (cây lớn, đất khô, lưu game - xem TimeManager.GoToSleep) rồi sáng dần lại.
// N hoặc bước ra khỏi giường: huỷ. Hộp thoại và màn đen được tạo bằng code nên chỉ cần gắn script vào object giường.
[RequireComponent(typeof(BoxCollider2D))]
public class Bed : MonoBehaviour
{
    [SerializeField] private KeyCode yesKey = KeyCode.Y;
    [SerializeField] private KeyCode noKey = KeyCode.N;

    [Tooltip("Chỗ người chơi đứng khi thức dậy. Để trống = giữ nguyên chỗ cũ.")]
    [SerializeField] private Transform wakeUpPoint;

    [Tooltip("Thời gian màn hình tối dần / sáng dần (giây).")]
    [SerializeField] private float fadeDuration = 1f;

    [Tooltip("Thời gian giữ màn hình đen trước và sau khi sang ngày (giây).")]
    [SerializeField] private float blackScreenDuration = 1.5f;

    // [MP-HOOK] BF-12: Waiting = voted and lying in bed until every player is ready; FallingAsleep = synchronized fade-out.
    private enum State { Idle, Asking, Waiting, FallingAsleep, Sleeping }
    private State state = State.Idle;

    private GameObject dialog;
    private TMP_Text dialogText;
    private string askMessage;
    private CanvasGroup screenFade;
    private TMP_Text screenText;


    // Lúc gắn script: collider (tự thêm, vừa khít hình giường) chuyển thành vùng trigger.
    private void Reset()
    {
        GetComponent<BoxCollider2D>().isTrigger = true;
    }

    private void Awake()
    {
        BuildUI();
    }

    // [MP-HOOK] BF-12: co-op Sleep Vote feedback and the fade shared by everyone in bed.
    private void OnEnable()
    {
        TimeManagerNetworkBridge.OnSleepVoteChanged += HandleSleepVoteChanged;
        TimeManagerNetworkBridge.OnSleepStarted += HandleNetworkSleepStarted;
        TimeManagerNetworkBridge.OnSleepCompleted += HandleNetworkSleepCompleted;
    }

    private void OnDisable()
    {
        TimeManagerNetworkBridge.OnSleepVoteChanged -= HandleSleepVoteChanged;
        TimeManagerNetworkBridge.OnSleepStarted -= HandleNetworkSleepStarted;
        TimeManagerNetworkBridge.OnSleepCompleted -= HandleNetworkSleepCompleted;

        // [MP-HOOK] BF-12: bed removed (pickaxe) or scene unloaded while the local player lies in it -> release the player.
        if (state == State.Waiting || state == State.FallingAsleep || state == State.Sleeping)
        {
            TimeManagerNetworkBridge bridge = GetSpawnedTimeBridge();
            if (state == State.Waiting && bridge != null) bridge.CancelSleepVote();
            if (PlayerMovement.instance != null) PlayerMovement.instance.isSleeping = false;
            state = State.Idle;
        }
    }

    private void Update()
    {
        // [MP-HOOK] Only read local sleep controls when gameplay input is eligible.
        if (!GameplayInputGate.CanRead) return;

        // [MP-HOOK] BF-12: get out of bed (cancel the vote) before every player is ready.
        if (state == State.Waiting)
        {
            if (Input.GetKeyDown(noKey)) LeaveSleepVote();
            return;
        }

        if (state != State.Asking) return;

        if (Input.GetKeyDown(yesKey))
        {
            // [MP-HOOK] Route sleep confirmation through TimeManagerNetworkBridge Sleep Vote in multiplayer.
            TimeManagerNetworkBridge bridge = GetSpawnedTimeBridge();
            if (bridge != null)
            {
                JoinSleepVote(bridge);
                return;
            }
            StartCoroutine(SleepRoutine());
        }
        else if (Input.GetKeyDown(noKey))
        {
            SetAsking(false);
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = collision.GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsOwner) return;
        }
        if (state == State.Idle && collision.CompareTag("Player")) SetAsking(true);
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = collision.GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsOwner) return;
        }
        if (state == State.Asking && collision.CompareTag("Player")) SetAsking(false);
    }

    private void SetAsking(bool asking)
    {
        state = asking ? State.Asking : State.Idle;
        if (asking) dialogText.text = askMessage;
        dialog.SetActive(asking);
    }

    // [MP-HOOK] BF-12: Sleep Vote flow (co-op and Play Solo on the farm). The day only changes when every player is in bed.
    private static TimeManagerNetworkBridge GetSpawnedTimeBridge()
    {
        bool isNetworked = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        TimeManagerNetworkBridge bridge = TimeManagerNetworkBridge.Instance;
        return isNetworked && bridge != null && bridge.IsSpawned ? bridge : null;
    }

    private void JoinSleepVote(TimeManagerNetworkBridge bridge)
    {
        state = State.Waiting;
        if (PlayerMovement.instance != null) PlayerMovement.instance.isSleeping = true;

        int required = Mathf.Max(1, bridge.SleepVoteRequiredCount);
        ShowWaitingText(Mathf.Min(bridge.SleepVoteReadyCount + 1, required), required);
        bridge.RequestSleepVote();
    }

    private void LeaveSleepVote()
    {
        TimeManagerNetworkBridge bridge = GetSpawnedTimeBridge();
        if (bridge != null) bridge.CancelSleepVote();
        if (PlayerMovement.instance != null) PlayerMovement.instance.isSleeping = false;

        // Still standing on the bed: ask again.
        SetAsking(true);
    }

    private void ShowWaitingText(int ready, int required)
    {
        dialogText.text = $"Đang chờ mọi người đi ngủ... ({ready}/{required})\n<color=#FFD54F>[{noKey}]</color> Thức dậy";
    }

    private void HandleSleepVoteChanged(int ready, int required)
    {
        if (state == State.Waiting) ShowWaitingText(ready, required);
    }

    // Every player is in bed: fade out together; the server changes the day once the screens are black.
    private void HandleNetworkSleepStarted()
    {
        if (state != State.Waiting) return;

        state = State.FallingAsleep;
        dialog.SetActive(false);
        screenText.text = "Zzz...";
        StopAllCoroutines();
        StartCoroutine(Fade(screenFade.alpha, 1f));
    }

    // The server reached the next morning (vote or 02:00 AM pass-out): wake up like the house bed.
    private void HandleNetworkSleepCompleted()
    {
        if (state != State.Waiting && state != State.FallingAsleep) return;

        StopAllCoroutines();
        StartCoroutine(NetworkWakeUpRoutine());
    }

    private IEnumerator NetworkWakeUpRoutine()
    {
        state = State.Sleeping;
        dialog.SetActive(false);
        if (screenFade.alpha < 1f)
        {
            screenText.text = "Zzz...";
            yield return Fade(screenFade.alpha, 1f);
        }
        // The host has already settled and saved the night before sending sleep completion.
        yield return new WaitUntil(() => !ShippingSummaryUI.IsShowing);
        ActManager.instance.Action(QuestType.Sleep);
        yield return WakeUpRoutine(PlayerMovement.instance);
    }

    private IEnumerator SleepRoutine()
    {
        state = State.Sleeping;
        dialog.SetActive(false);

        PlayerMovement player = PlayerMovement.instance;
        if (player != null) player.isSleeping = true;

        screenText.text = "Zzz...";
        yield return Fade(0f, 1f);
        yield return new WaitForSecondsRealtime(blackScreenDuration);

        //    PlayerStamina.Instance.ResetStamina();
        ActManager.instance.Action(QuestType.Sleep);
        ShippingSettlement.SettleDay();
        yield return new WaitUntil(() => !ShippingSummaryUI.IsShowing);
        TimeManager.GoToSleep();
        yield return WakeUpRoutine(player);
    }

    // Shared morning sequence (house bed and co-op Sleep Vote): wake-up point, greeting, fade in, unlock movement.
    private IEnumerator WakeUpRoutine(PlayerMovement player)
    {
        state = State.Sleeping;
        if (player != null && wakeUpPoint != null) player.transform.position = wakeUpPoint.position;

        screenText.text = "Chào buổi sáng!\nMột ngày mới đã bắt đầu.";
        yield return new WaitForSecondsRealtime(blackScreenDuration);
        yield return Fade(1f, 0f);

        if (player != null) player.isSleeping = false;
        state = State.Idle;
    }

    private IEnumerator Fade(float from, float to)
    {
        for (float time = 0f; time < fadeDuration; time += Time.unscaledDeltaTime)
        {
            screenFade.alpha = Mathf.Lerp(from, to, time / fadeDuration);
            yield return null;
        }
        screenFade.alpha = to;
    }

    // Canvas phủ màn hình: lớp đen (tối dần khi ngủ) + hộp thoại hỏi ở cạnh dưới.
    private void BuildUI()
    {
        Canvas canvas = new GameObject("Bed UI", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.transform.SetParent(transform, false);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);

        Image black = CreateImage("Screen Fade", canvas.transform, Color.black);
        Stretch(black.rectTransform);
        screenFade = black.gameObject.AddComponent<CanvasGroup>();
        screenFade.alpha = 0f;
        screenFade.blocksRaycasts = false;
        screenText = CreateText(black.transform, 56f);

        Image box = CreateImage("Sleep Dialog", canvas.transform, new Color(0f, 0f, 0f, 0.75f));
        box.rectTransform.anchorMin = box.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        box.rectTransform.sizeDelta = new Vector2(820f, 170f);
        box.rectTransform.anchoredPosition = new Vector2(0f, 150f);
        askMessage = $"Đi ngủ đến sáng hôm sau?\n<color=#FFD54F>[{yesKey}]</color> Có        <color=#FFD54F>[{noKey}]</color> Không";
        dialogText = CreateText(box.transform, 40f);
        dialogText.text = askMessage;
        dialog = box.gameObject;
        dialog.SetActive(false);
    }

    private static Image CreateImage(string name, Transform parent, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        return image;
    }

    private static TMP_Text CreateText(Transform parent, float fontSize)
    {
        TextMeshProUGUI text = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(parent, false);
        Stretch(text.rectTransform);
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
