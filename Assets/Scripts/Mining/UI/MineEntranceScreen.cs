using BlitzyUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Màn hình cửa vào hầm mỏ (kế thừa BlitzyUI.Screen, quản lý bởi BlitzyUI.UIManager).
// Cho phép vào thẳng Tầng 1, mở bảng chọn Thang máy hoặc đóng (ESC).
[RequireComponent(typeof(Canvas))]
public class MineEntranceScreen : BlitzyUI.Screen
{
    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text progressText;
    [SerializeField] private Button enterFloor1Button;
    [SerializeField] private Button openElevatorButton;
    [SerializeField] private Button closeButton;

    private MineEntrance currentEntrance;
    private MineFloorDatabase currentDatabase;
    private bool hasLockedMovement = false;
    private bool listenersBound = false;

    public void ConfigureReferences(
        TMP_Text title,
        TMP_Text progress,
        Button enterFloor1,
        Button openElevator,
        Button close)
    {
        titleText = title;
        progressText = progress;
        enterFloor1Button = enterFloor1;
        openElevatorButton = openElevator;
        closeButton = close;
    }

    public override void OnSetup()
    {
        keepCached = true;
        BindListeners();
    }

    public override void OnPush(Data data)
    {
        BindListeners();

        currentEntrance = null;
        currentDatabase = null;

        if (data != null)
        {
            data.TryGet<MineEntrance>("entrance", out currentEntrance);
            data.TryGet<MineFloorDatabase>("database", out currentDatabase);
        }

        if (currentDatabase == null && currentEntrance != null)
        {
            currentDatabase = currentEntrance.FloorDatabase;
        }

        RefreshUI();
        LockMovement(true);

        PushFinished();
    }

    public override void OnPop()
    {
        LockMovement(false);
        PopFinished();
    }

    public override void OnFocus()
    {
        RefreshUI();
    }

    public override void OnFocusLost() { }

    private void OnDestroy()
    {
        UnbindListeners();
        LockMovement(false);
    }

    private void RefreshUI()
    {
        int deepest = MineTransitionContext.GetDeepestFloorReached();
        int maxFloor = currentDatabase != null ? currentDatabase.MaxFloorNumber : 0;

        if (titleText != null)
        {
            titleText.text = "HẦM MỎ – THE MINES";
        }

        if (progressText != null)
        {
            // Không có database thì chỉ hiện tầng sâu nhất, tránh ghi cứng tổng số tầng
            progressText.text = maxFloor > 0
                ? $"Tầng sâu nhất đã đạt: {deepest} / {maxFloor}"
                : $"Tầng sâu nhất đã đạt: {deepest}";
        }

        if (openElevatorButton != null)
        {
            openElevatorButton.interactable = true;
        }
    }

    private void HandleEnterFloor1Clicked()
    {
        MineEntrance entrance = currentEntrance;
        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePopTo(ScreenIds.MineEntrance, include: true);
        }

        if (entrance != null)
        {
            entrance.EnterMine(1);
        }
    }

    private void HandleOpenElevatorClicked()
    {
        if (UIManager.Instance == null) return;

        Data data = new Data();
        if (currentEntrance != null) data.Add("entrance", currentEntrance);
        if (currentDatabase != null) data.Add("database", currentDatabase);
        UIManager.Instance.QueuePush(ScreenIds.MineElevator, data);
    }

    private void HandleCloseClicked()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePopTo(ScreenIds.MineEntrance, include: true);
        }
    }

    private void BindListeners()
    {
        if (listenersBound) return;
        listenersBound = true;

        if (enterFloor1Button != null) enterFloor1Button.onClick.AddListener(HandleEnterFloor1Clicked);
        if (openElevatorButton != null) openElevatorButton.onClick.AddListener(HandleOpenElevatorClicked);
        if (closeButton != null) closeButton.onClick.AddListener(HandleCloseClicked);
    }

    private void UnbindListeners()
    {
        if (!listenersBound) return;
        listenersBound = false;

        if (enterFloor1Button != null) enterFloor1Button.onClick.RemoveListener(HandleEnterFloor1Clicked);
        if (openElevatorButton != null) openElevatorButton.onClick.RemoveListener(HandleOpenElevatorClicked);
        if (closeButton != null) closeButton.onClick.RemoveListener(HandleCloseClicked);
    }

    private void LockMovement(bool locked)
    {
        if (locked == hasLockedMovement) return;
        hasLockedMovement = locked;

        if (PlayerMovement.instance != null)
        {
            PlayerMovement.instance.SetMovementLocked(locked);
        }
    }
}
