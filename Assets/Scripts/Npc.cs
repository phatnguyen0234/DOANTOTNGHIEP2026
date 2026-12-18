using System;
using UnityEngine;

public class Npc : MonoBehaviour
{
    [SerializeField] private NPCDialogueData dialogueData;
    [SerializeField] private KeyCode interactKey;
    private bool playerInRange;
    private bool isTalking;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        // [MP-HOOK] Gate the local dialogue interaction shortcut.
        if (!playerInRange || isTalking || !GameplayInputGate.CanRead || !Input.GetKeyDown(interactKey)) return;
        string[] lines = ChooseLines();
        if(lines == null || lines.Length == 0) return;
        isTalking = true;
        DialogueUI.instance.ShowDialogue(dialogueData.npcName, lines, OnDialogueFinished);
    }

    private string[] ChooseLines()
    {
        if (dialogueData == null) return null;
        foreach(NPCDialogueData.DialogueEntry entry in dialogueData.dialogueEntries)
        {
            if(entry != null && ActManager.instance.GetQuestStatus(entry.questData) == entry.questStatus)
            {
                return entry.lines;
            }
        }
        return null;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if(!playerInRange && collision.CompareTag("Player"))
        {
            playerInRange = true;
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (playerInRange && collision.CompareTag("Player"))
        {
            playerInRange = false;
        }
    }

    private void OnDialogueFinished()
    {
        isTalking = false;
        ActManager.instance.TalkedToNPC(dialogueData.npcId);
    }
}
