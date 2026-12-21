using NUnit.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ActBannerUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup screenFade;
    [SerializeField] private CanvasGroup introBlackScreen;
    [SerializeField] private TMP_Text textTile;
    [SerializeField] private TMP_Text subTitle;
    [SerializeField] private float fadeDuration = 1f;
    [SerializeField] private float duration = 2.5f;
    [SerializeField] private Button questAlertButton;
    [SerializeField] private GameObject questPanel;
    [SerializeField] private Transform questListContent;
    [SerializeField] private TMP_Text questEntryPrefab;
    [SerializeField] private Button closeButton;
    private bool isPlayingBanner;
    private bool hasPendingQuest;
    
    //1 biến button
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    void OnEnable()
    {
        ActManager.OnActStarted += PassAct;
        ActManager.OnNewQuestAvailable += NotifyQuest;
        ActManager.OnQuestCompleted += HideAlertIfNoQuest;
        questAlertButton.onClick.AddListener(OnQuestAlertClick);
        closeButton.onClick.AddListener(CloseQuestPanel);
    }

    void OnDisable()
    {
        ActManager.OnActStarted -= PassAct;
        ActManager.OnNewQuestAvailable -= NotifyQuest;
        ActManager.OnQuestCompleted -= HideAlertIfNoQuest;
        questAlertButton.onClick.RemoveListener(OnQuestAlertClick);
        closeButton.onClick.RemoveListener(CloseQuestPanel);
    }

    public void NotifyQuest()
    {
        if (isPlayingBanner) hasPendingQuest = true;
        else ShowQuestAlert();
    }

    private void ShowQuestAlert()
    {
        questAlertButton.gameObject.SetActive(true);
    }

    private void OnQuestAlertClick()
    {
        foreach(Transform child in questListContent)
        {
            Destroy(child.gameObject);
        }
        List<QuestData> quests = ActManager.instance.GetActiveQuests();
        foreach(QuestData quest in quests)
        {
            TMP_Text entry = Instantiate(questEntryPrefab, questListContent);
            entry.text = quest.subTitle;
        }
        questPanel.SetActive(true);
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = true;
    }

    private void CloseQuestPanel()
    {
        questPanel.SetActive(false);
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = false;
    }

    private void HideAlertIfNoQuest()
    {
        List<QuestData> quests = ActManager.instance.GetActiveQuests();
        if (quests.Count == 0) questAlertButton.gameObject.SetActive(false);
    }

    public void PassAct(ActData data)
    {
        StartCoroutine(Chuyenman(data));
    }

    private IEnumerator Chuyenman(ActData data)
    {
        isPlayingBanner = true;
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = true;
        yield return FadeGroup(introBlackScreen, 1f, 0f, duration);
       // yield return new WaitForSecondsRealtime(data.DisplayDuration);
        textTile.text = data.ActTitle;
        subTitle.text = data.ActSubtitle;
        yield return FadeGroup(screenFade, 0f, 1f, fadeDuration);
        yield return new WaitForSecondsRealtime(data.DisplayDuration);
        yield return FadeGroup(screenFade, 1f, 0f, fadeDuration);
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = false;
        isPlayingBanner = false;
        if(hasPendingQuest)
        {
            hasPendingQuest = false;
            ShowQuestAlert();
        }
    }


    private IEnumerator FadeGroup(CanvasGroup targetGroup, float from, float to, float duration)
    {
        for (float time = 0f; time < duration; time += Time.unscaledDeltaTime)
        {
            targetGroup.alpha = Mathf.Lerp(from, to, time / duration);
            yield return null;
        }
        targetGroup.alpha = to;
    }
}
