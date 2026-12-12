using System;

[Serializable]
public class QuestProgressData
{
    public bool hasNotifiedUI;
    public enum QuestStatus
    {
        Locked,
        InProgress,
        ReadyToAccept,
        Completed
    }
    public string questId;
    public int amount;
    public QuestStatus status;

    public QuestProgressData(string questId, int amount, bool hasNotifiedUI)
    {
        this.questId = questId;
        this.amount = amount;
        this.hasNotifiedUI = hasNotifiedUI;
    }

    public void SetStatus(QuestStatus status)
    {
        this.status = status;
    }
}