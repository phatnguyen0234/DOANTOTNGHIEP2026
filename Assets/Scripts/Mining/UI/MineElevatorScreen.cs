using System.Collections.Generic;
using BlitzyUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Màn hình chọn mốc Thang máy (kế thừa BlitzyUI.Screen).
// Đọc mốc tầng mở khóa qua MineTransitionContext.GetHighestElevatorFloor() (sẵn sàng nối Phase 5).
[RequireComponent(typeof(Canvas))]
public class MineElevatorScreen : BlitzyUI.Screen
{
    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private Transform floorButtonContainer;
    [SerializeField] private Button floorButtonTemplate;
    [SerializeField] private Button backButton;

    private MineEntrance currentEntrance;
    private MineFloorDatabase currentDatabase;
    private readonly List<Button> spawnedButtons = new List<Button>();
    private bool hasLockedMovement = false;
    private bool listenersBound = false;

    public void ConfigureReferences(
        TMP_Text title,
        TMP_Text subtitle,
        Transform container,
        Button buttonTemplate,
        Button back)
    {
        titleText = title;
        subtitleText = subtitle;
        floorButtonContainer = container;
        floorButtonTemplate = buttonTemplate;
        backButton = back;
    }

    public override void OnSetup()
    {
        keepCached = true;
        if (floorButtonTemplate != null)
        {
            floorButtonTemplate.gameObject.SetActive(false);
        }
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

        RebuildFloorButtons();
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
        RebuildFloorButtons();
    }

    public override void OnFocusLost() { }

    private void OnDestroy()
    {
        UnbindListeners();
        ClearSpawnedButtons();
        LockMovement(false);
    }

    private void RebuildFloorButtons()
    {
        ClearSpawnedButtons();

        int highestElevatorFloor = MineTransitionContext.GetHighestElevatorFloor();

        if (titleText != null)
        {
            titleText.text = "THANG MÁY HẦM MỎ";
        }

        if (subtitleText != null)
        {
            subtitleText.text = $"Mốc cao nhất đã mở: Tầng {highestElevatorFloor}";
        }

        if (floorButtonContainer == null || floorButtonTemplate == null) return;

        IReadOnlyList<int> milestones = currentDatabase != null &&
                                        currentDatabase.ElevatorMilestones != null &&
                                        currentDatabase.ElevatorMilestones.Count > 0
            ? currentDatabase.ElevatorMilestones
            : new int[] { 1, 5 };

        for (int i = 0; i < milestones.Count; i++)
        {
            int floorNumber = milestones[i];
            bool isUnlocked = floorNumber <= highestElevatorFloor;

            Button btn = Instantiate(floorButtonTemplate, floorButtonContainer);
            btn.gameObject.SetActive(true);
            btn.name = $"FloorBtn_{floorNumber}";
            btn.interactable = isUnlocked;

            TMP_Text label = btn.GetComponentInChildren<TMP_Text>();
            if (label != null)
            {
                label.text = isUnlocked
                    ? $"Tầng {floorNumber} – Đi tới ngay"
                    : $"Tầng {floorNumber} (Chưa mở khóa)";
            }

            Image bg = btn.GetComponent<Image>();
            if (bg != null)
            {
                bg.color = isUnlocked
                    ? new Color(0.24f, 0.48f, 0.30f, 1f)
                    : new Color(0.28f, 0.28f, 0.30f, 0.85f);
            }

            int capturedFloor = floorNumber;
            btn.onClick.AddListener(() => HandleSelectFloor(capturedFloor));
            spawnedButtons.Add(btn);
        }
    }

    private void HandleSelectFloor(int floorNumber)
    {
        int highestElevatorFloor = MineTransitionContext.GetHighestElevatorFloor();
        if (floorNumber > highestElevatorFloor) return;

        MineEntrance entrance = currentEntrance;

        if (UIManager.Instance != null)
        {
            if (UIManager.Instance.GetScreen(ScreenIds.MineEntrance) != null)
            {
                UIManager.Instance.QueuePopTo(ScreenIds.MineEntrance, include: true);
            }
            else
            {
                UIManager.Instance.QueuePopTo(ScreenIds.MineElevator, include: true);
            }
        }

        if (entrance != null)
        {
            entrance.EnterMine(floorNumber);
        }
        else if (MineSystem.Instance != null)
        {
            MineSystem.Instance.LoadFloor(floorNumber);
        }
    }

    private void HandleBackClicked()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePop();
        }
    }

    private void ClearSpawnedButtons()
    {
        for (int i = 0; i < spawnedButtons.Count; i++)
        {
            if (spawnedButtons[i] != null)
            {
                spawnedButtons[i].onClick.RemoveAllListeners();
                Destroy(spawnedButtons[i].gameObject);
            }
        }
        spawnedButtons.Clear();
    }

    private void BindListeners()
    {
        if (listenersBound) return;
        listenersBound = true;

        if (backButton != null) backButton.onClick.AddListener(HandleBackClicked);
    }

    private void UnbindListeners()
    {
        if (!listenersBound) return;
        listenersBound = false;

        if (backButton != null) backButton.onClick.RemoveListener(HandleBackClicked);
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
