using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NPCDialogueData", menuName = "NPC/NPCDialogueData")]
public class NPCDialogueData : ScriptableObject
{
    [System.Serializable]
    public class DialogueEntry
    {
        public QuestData questData;
        public QuestProgressData.QuestStatus questStatus;
        [TextArea(3, 10)] public string[] lines;
    }

    public string npcId;
    public string npcName;
    public List<DialogueEntry> dialogueEntries = new();
}
