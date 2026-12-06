using System;
using BlitzyUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Màn hình thông báo khi Player gục ngã trong hầm mỏ (kế thừa BlitzyUI.Screen).
// Sẵn sàng nhận kích hoạt từ Phase 4 (PlayerHealth.OnKnockedOut) hoặc bất kỳ nguồn knockout nào.
[RequireComponent(typeof(Canvas))]
public class MineKnockoutScreen : BlitzyUI.Screen
{
    [Header("UI References")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private Button returnToFarmButton;

    private Action onConfirmCallback;
    private bool hasConfirmed = false;
    private bool hasLockedMovement = false;
    private bool listenersBound = false;

    public void ConfigureReferences(TMP_Text title, TMP_Text message, Button returnButton)
    {
        titleText = title;
        messageText = message;
        returnToFarmButton = returnButton;
    }

    public override void OnSetup()
    {
        keepCached = true;
        BindListeners();
    }

    public override void OnPush(Data data)
    {
        BindListeners();
        hasConfirmed = false;
        onConfirmCallback = null;

        string reason = "Bạn đã gục ngã trong hầm mỏ!";
        int floor = MineSystem.Instance != null && MineSystem.Instance.Session != null
            ? MineSystem.Instance.Session.currentFloor
            : 1;

        if (data != null)
        {
            if (data.TryGet<string>("reason", out string customReason) && !string.IsNullOrEmpty(customReason))
            {
                reason = customReason;
            }
            if (data.TryGet<int>("floor", out int customFloor) && customFloor > 0)
            {
                floor = customFloor;
            }
            data.TryGet<Action>("onConfirm", out onConfirmCallback);
        }

        if (titleText != null)
        {
            titleText.text = "BẠN ĐÃ GỤC NGÃ";
        }

        if (messageText != null)
        {
            messageText.text = $"{reason}\nBạn dừng bước tại Tầng {floor} và sẽ được đưa về nông trại.";
        }

        LockMovement(true);
        PushFinished();
    }

    public override void OnPop()
    {
        LockMovement(false);
        if (!hasConfirmed)
        {
            // Kể cả khi người chơi nhấn ESC để đóng màn hình knockout, vẫn đưa về Farm an toàn tránh kẹt trạng thái chết
            ExecuteReturnAction();
        }
        PopFinished();
    }

    public override void OnFocus() { }
    public override void OnFocusLost() { }

    private void OnDestroy()
    {
        UnbindListeners();
        LockMovement(false);
    }

    private void HandleReturnClicked()
    {
        if (hasConfirmed) return;
        hasConfirmed = true;

        if (UIManager.Instance != null)
        {
            UIManager.Instance.QueuePopTo(ScreenIds.MineKnockout, include: true);
        }

        ExecuteReturnAction();
    }

    private void ExecuteReturnAction()
    {
        hasConfirmed = true;
        if (onConfirmCallback != null)
        {
            Action cb = onConfirmCallback;
            onConfirmCallback = null;
            cb.Invoke();
            return;
        }

        if (MineSystem.Instance != null)
        {
            MineSystem.Instance.ExitMineToFarm();
        }
    }

    private void BindListeners()
    {
        if (listenersBound) return;
        listenersBound = true;

        if (returnToFarmButton != null) returnToFarmButton.onClick.AddListener(HandleReturnClicked);
    }

    private void UnbindListeners()
    {
        if (!listenersBound) return;
        listenersBound = false;

        if (returnToFarmButton != null) returnToFarmButton.onClick.RemoveListener(HandleReturnClicked);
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
