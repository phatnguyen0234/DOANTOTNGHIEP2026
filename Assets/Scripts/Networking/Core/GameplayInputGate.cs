using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Eligibility for local gameplay input. UI events and world simulation are independent.</summary>
public static class GameplayInputGate
{
    private static GameObject selectedObject;
    private static TMP_InputField tmpInput;
    private static InputField legacyInput;
    private static int lastTextInputFrame = int.MinValue;

    public static bool IsSessionActive
    {
        get
        {
            NetworkSessionService session = NetworkSessionService.Instance;
            return session != null && session.IsSessionReady && Time.frameCount > session.ReadyFrame;
        }
    }

    public static bool CanRead => IsSessionActive && !IsTextInputReserved;

    public static bool IsTextInputReserved
    {
        get
        {
            ObserveTextFocus();
            int frame = Time.frameCount;
            // OnDeselect or submit may have already cleared focus before gameplay Update runs.
            return lastTextInputFrame == frame || lastTextInputFrame == frame - 1;
        }
    }

    internal static void ObserveTextFocus()
    {
        EventSystem eventSystem = EventSystem.current;
        GameObject selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
        if (selected != selectedObject)
        {
            selectedObject = selected;
            tmpInput = selected != null ? selected.GetComponent<TMP_InputField>() : null;
            legacyInput = selected != null ? selected.GetComponent<InputField>() : null;
        }

        if ((tmpInput != null && tmpInput.isActiveAndEnabled && tmpInput.isFocused) ||
            (legacyInput != null && legacyInput.isActiveAndEnabled && legacyInput.isFocused))
        {
            lastTextInputFrame = Time.frameCount;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        selectedObject = null;
        tmpInput = null;
        legacyInput = null;
        lastTextInputFrame = int.MinValue;
    }
}
