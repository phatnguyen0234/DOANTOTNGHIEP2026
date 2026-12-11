using System;
using System.Collections;
using TMPro;
using UnityEngine;

public class ScreenFader : MonoBehaviour
{
    [SerializeField] private CanvasGroup screenFade;
    [SerializeField] private TMP_Text screenText;
    [SerializeField] private float blackScreenDuration = 1.5f;
    [SerializeField] private float fadeDuration = 1f;
    public static ScreenFader Instance;

    private bool isPassoutRunning = false;
    private bool isCustomTransitionRunning = false;

    public bool IsTransitioning => isPassoutRunning || isCustomTransitionRunning;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void ConfigureReferences(CanvasGroup fadeGroup, TMP_Text text)
    {
        screenFade = fadeGroup;
        screenText = text;
    }

    public void TriggerPassOutSleep()
    {
        if (isPassoutRunning) return;
        StartCoroutine(PassoutRoutine());
    }

    public Coroutine FadeTransition(
        Action midAction,
        string message = null,
        float customFadeDuration = 0.25f,
        float holdDuration = 0.25f,
        Action onComplete = null)
    {
        return StartCoroutine(FadeTransitionRoutine(midAction, message, customFadeDuration, holdDuration, onComplete));
    }

    private IEnumerator FadeTransitionRoutine(
        Action midAction,
        string message,
        float customFadeDuration,
        float holdDuration,
        Action onComplete)
    {
        isCustomTransitionRunning = true;
        try
        {
            if (screenText != null)
            {
                screenText.text = message ?? string.Empty;
            }
            if (screenFade != null)
            {
                screenFade.blocksRaycasts = true;
            }

            yield return Fade(0f, 1f, Mathf.Max(0.05f, customFadeDuration));

            midAction?.Invoke();

            if (holdDuration > 0f)
            {
                yield return new WaitForSecondsRealtime(holdDuration);
            }

            yield return Fade(1f, 0f, Mathf.Max(0.05f, customFadeDuration));

            if (screenText != null)
            {
                screenText.text = string.Empty;
            }
            if (screenFade != null)
            {
                screenFade.blocksRaycasts = false;
            }
        }
        finally
        {
            isCustomTransitionRunning = false;
            onComplete?.Invoke();
        }
    }

    private IEnumerator PassoutRoutine()
    {
        isPassoutRunning = true;
        if (PlayerMovement.instance != null)
        {
            PlayerMovement.instance.isSleeping = true;
        }
        if (screenText != null)
        {
            screenText.text = "Bạn đã bị gục đi vì kiệt sức...!";
        }
        if (screenFade != null)
        {
            screenFade.blocksRaycasts = true;
        }
        yield return Fade(0f, 1f);
        yield return new WaitForSecondsRealtime(blackScreenDuration);
        if (PlayerStamina.Instance != null)
        {
            PlayerStamina.Instance.ResetStamina();
        }
        TimeManager.GoToSleep();
        if (screenText != null)
        {
            screenText.text = "Chào buổi sáng!\nMột ngày mới đã bắt đầu.";
        }
        yield return new WaitForSecondsRealtime(blackScreenDuration);
        yield return Fade(1f, 0f);
        if (screenFade != null)
        {
            screenFade.blocksRaycasts = false;
        }
        if (PlayerMovement.instance != null)
        {
            PlayerMovement.instance.isSleeping = false;
        }
        isPassoutRunning = false;
    }

    private IEnumerator Fade(float from, float to)
    {
        yield return Fade(from, to, fadeDuration);
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        if (screenFade == null) yield break;
        if (duration <= 0f)
        {
            screenFade.alpha = to;
            yield break;
        }
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            screenFade.alpha = Mathf.Lerp(from, to, time / duration);
            yield return null;
        }
        screenFade.alpha = to;
    }
}

