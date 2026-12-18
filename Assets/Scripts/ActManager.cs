using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ActManager : MonoBehaviour
{
    //TODO: bien co de check luc new game
    [SerializeField] private List<ActData> actList = new();
    private ActData data;
    [SerializeField] private CurrentActData currentActData;
    public static ActManager instance;
    public static event Action<ActData> OnActStarted;
    public static event Action OnNewQuestAvailable;
    public bool hasLoaded = false;
    public CurrentActData currentData => currentActData;
    bool isReady = false;   
    //TODO: [SerializeField] private Vector2 position;
    private void Awake()
    {
        if(instance != null && instance != this)
        {
            Destroy(this.gameObject);
        }
        else
        {
            instance = this;
            DontDestroyOnLoad(this.gameObject);
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene arg0, LoadSceneMode arg1)
    {
        if (instance != this) return;
        if (isReady == false) return;
        if (!currentActData.hasShownIntro) Init();
        else CheckNewQuests();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }
    private IEnumerator Start()
    {
        if(instance != this) yield break;
        yield return new WaitUntil(() => PlayerMovement.Instance != null);
        isReady = true;
        Init();
    }

    public void Init()
    {
        if (currentActData.isAllActsCompleted) return;
        foreach(ActData act in actList)
        {
            if(currentActData.currentActNumber == act.ActNumber)
            {
                data = act;
                break;
            }
        }
        if (!currentActData.hasShownIntro)
        {
            OnActStarted?.Invoke(data);
            currentActData.hasShownIntro = true;
        }
        if(currentActData.currentQuest == null || currentActData.currentQuest.Count == 0)
        {
            foreach(QuestData quest in data.quest)
            {
                QuestProgressData progress = new QuestProgressData(quest.questId, 0, false);
                if (quest.triggerType == TriggerType.AutoStart) progress.SetStatus(QuestProgressData.QuestStatus.InProgress);
                else progress.SetStatus(QuestProgressData.QuestStatus.Locked);
                currentActData.currentQuest.Add(progress);
            }
        }
        CheckNewQuests();
    }

    private void CheckNewQuests()
    {
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            if(progress.status == QuestProgressData.QuestStatus.InProgress && !progress.hasNotifiedUI)
            {
                OnNewQuestAvailable?.Invoke();
                break;
            }
        }
    }

    private QuestData GetQuestData(string questId)
    {
        foreach(QuestData quest in data.quest)
        {
            if(quest.questId == questId) return quest;
        }
        return null;
    }

    public List<QuestData> TakeNewQuests()
    {
        List<QuestData> newQuests = new List<QuestData>();
        foreach(QuestProgressData progess in currentActData.currentQuest)
        {
            if(progess.status == QuestProgressData.QuestStatus.InProgress && !progess.hasNotifiedUI)
            {
                QuestData quest = GetQuestData(progess.questId);
                if (quest != null)
                {
                    newQuests.Add(quest);
                    progess.hasNotifiedUI = true;
                }
            }
        }
        return newQuests;
    }

    public QuestProgressData.QuestStatus GetQuestStatus(QuestData quest)
    {
        foreach (QuestProgressData progress in currentActData.currentQuest)
        {
            if (progress.questId == quest.questId)
            {
                return progress.status;
            }
        }
        return QuestProgressData.QuestStatus.Locked;
    }

    public void TalkedToNPC(string npcId)
    {
        if(string.IsNullOrEmpty(npcId)) return;
        Action(QuestType.TalkNPC, npcId);
        TriggerQuests(TriggerType.TalkNPC, npcId);
    }

    public void Action(QuestType type, string targetId = "")
    {
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            if(progress.status == QuestProgressData.QuestStatus.InProgress)
            {
                QuestData currentQuest = GetQuestData(progress.questId);
                if (currentQuest == null) continue;
                if(currentQuest.questType == type && (string.IsNullOrEmpty(currentQuest.targetId) || currentQuest.targetId == targetId))
                {
                    progress.amount++;
                    if(progress.amount >= currentQuest.amountRequired)
                    {
                        progress.amount = currentQuest.amountRequired;
                        progress.status = QuestProgressData.QuestStatus.Completed;
                        GiveReward(currentQuest);
                        TriggerQuests(TriggerType.QuestCompleted, currentQuest.questId);
                    }
                }
            }
        }
        CheckActCompletion();
    }

    private void CheckActCompletion()
    {
        if (currentActData.isAllActsCompleted || currentActData.currentQuest.Count == 0) return;
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            if (progress.status != QuestProgressData.QuestStatus.Completed)
            {
                return;
            }
        }
        CompleteAct();
    }

    private void CompleteAct()
    {
        currentActData.currentActNumber++;
        bool found = false;
        foreach(ActData act in actList)
        {
            if(currentActData.currentActNumber == act.ActNumber)
            {
                found = true;
                currentActData.currentQuest.Clear();
                currentActData.hasShownIntro = false;
                if(SceneManager.GetActiveScene().name == "Main")
                {
                    Init();
                }
                break;
            }
        }
        if(found == false)
        {
            currentActData.isAllActsCompleted = true;
        }
    }

    private void GiveReward(QuestData currentQuest)
    {
        if(currentQuest.rewardGold > 0 && PlayerMoney.Instance != null)
        {
            PlayerMoney.Instance.AddMoney(currentQuest.rewardGold);
        }
        if(currentQuest.rewardItem != null && currentQuest.rewardItemAmount > 0 && Inventory.Instance != null)
        {
            Inventory.Instance.AddItem(currentQuest.rewardItem, currentQuest.rewardItemAmount);
        }
    }

    private void TriggerQuests(TriggerType triggerType, string triggerId)
    {
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            QuestData currentquest = GetQuestData(progress.questId);
            if (currentquest == null) continue;
            if(currentquest.triggerType == triggerType && currentquest.triggerId == triggerId && progress.status == QuestProgressData.QuestStatus.Locked)
            {
                progress.status = QuestProgressData.QuestStatus.InProgress;
                progress.hasNotifiedUI = false;
            }
        }
        CheckNewQuests();
    }

    public void LoadData(CurrentActData data)
    {
        if (hasLoaded == true) return;
        hasLoaded = true;
        currentActData = data;
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            if(progress.status == QuestProgressData.QuestStatus.InProgress)
            {
                progress.hasNotifiedUI = false;
            }
        }
    }
}
