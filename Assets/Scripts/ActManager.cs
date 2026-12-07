using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

public class ActManager : MonoBehaviour
{
    //TODO: bien co de check luc new game
    [SerializeField] private List<ActData> actList = new();
    [SerializeField] private ActData data;
    [SerializeField] private CurrentActData currentActData;
    public static ActManager instance;
    public static event Action<ActData> OnActStarted;
    //TODO: [SerializeField] private Vector2 position;
    private void Awake()
    {
        instance = this;
    }

    private void Start()
    {
        //TODO: duyệt qua danh sách các hồi => láy ActData dựa vào curentactdat.currentActnumber
        //TODO: check hashown => nếu false => hiện => bắn thông báo sang ActBannerUI để chạy chuyển màn
        //TODO: duyệt qua list các quest trong hồi => questdata dựa vào curentdata.curentquest
        //TODO: duyệt xem trạng thái đang là gì => hiện UI cho phù hợp, đây là trạng thái Locked, InProgress, ReadyToAccept, Completed, nhưng cái nào là để hiện ! và người chơi chưa bấm vào nhỉ
        //OnActStarted?.Invoke(data);
        //TODO: PlayerMovement.instance.transform.position = postion;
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
                if (quest.triggerType == TriggerType.AutoStart) progress.SetSatus(QuestProgressData.QuestStatus.InProgress);
                else progress.SetSatus(QuestProgressData.QuestStatus.Locked);
                currentActData.currentQuest.Add(progress);
            }
        }
        foreach(QuestProgressData quest in currentActData.currentQuest)
        {
            if(quest.status == QuestProgressData.QuestStatus.InProgress && !quest.hasNotifiedUI)
            {
                //Ban event
            }
        }
    }

    private void Action(QuestType type, string targetId = "")
    {
        foreach(QuestProgressData progress in currentActData.currentQuest)
        {
            if(progress.status == QuestProgressData.QuestStatus.InProgress)
            {
                QuestData currentQuest = null;
                foreach (QuestData quest in data.quest)
                {
                    if(progress.questId == quest.questId)
                    {
                        currentQuest = quest;
                        break;
                    }
                }
                if (currentQuest == null) continue;
                if(currentQuest.questType == type && (string.IsNullOrEmpty(currentQuest.targetId) || currentQuest.targetId == targetId))
                {
                    progress.amount++;
                    if(progress.amount >= currentQuest.amountRequired)
                    {
                        progress.amount = currentQuest.amountRequired;
                        progress.status = QuestProgressData.QuestStatus.Completed;
                        //ham thuong;
                        //      - Phát event báo Quest hoàn thành để UI cập nhật / tắt dòng quest
                    }
                }
                // TODO 6: Phát event báo tiến độ thay đổi (OnQuestProgressUpdated) để UI cập nhật số (ví dụ 1/5 -> 2/5)
            }
        }
    }

    private void TriggerQuests(TriggerType triggerType, string triggerId)
    {
        foreach(QuestProgressData progess in currentActData.currentQuest)
        {
            QuestData currentquest = null;
            foreach(QuestData quest in data.quest)
            {
                if(progess.questId == quest.questId)
                {
                    currentquest = quest;
                    break;
                }
            }
            if (currentquest == null) continue;
            if(currentquest.triggerType == triggerType && currentquest.triggerId == triggerId && progess.status == QuestProgressData.QuestStatus.Locked)
            {
                progess.status = QuestProgressData.QuestStatus.InProgress;
            }
        }
    }
}
