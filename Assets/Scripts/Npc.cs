using System;
using TMPro;
using UnityEngine;

public class Npc : MonoBehaviour
{
    [SerializeField] private NPCDialogueData dialogueData;
    [SerializeField] private KeyCode interactKey;
    [SerializeField] private TMP_Text overheadText;
    [SerializeField] private GameObject defaultBubbleRoot;
    [SerializeField] private GameObject speechBubbleRoot;
    private bool playerInRange;
    private bool isTalking;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        overheadText.text = dialogueData.npcName;
        SetPrompt(false);
    }

    // Update is called once per frame
    void Update()
    {
        // [MP-HOOK] Gate the local dialogue interaction shortcut.
        if (!playerInRange || isTalking || !GameplayInputGate.CanRead || !Input.GetKeyDown(interactKey)) return;
        string[] lines = ChooseLines();
        if(lines == null || lines.Length == 0) return;
        isTalking = true;
        SetPrompt(false);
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
            if(ChooseLines() != null) SetPrompt(true);
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (playerInRange && collision.CompareTag("Player"))
        {
            playerInRange = false;
            SetPrompt(false);
        }
    }

    private void OnDialogueFinished()
    {
        isTalking = false;
        ActManager.instance.TalkedToNPC(dialogueData.npcId);
        if (playerInRange && ChooseLines() != null) SetPrompt(true);
    }

    private void SetPrompt(bool show)
    {
        if (speechBubbleRoot != null) speechBubbleRoot.SetActive(show);
        if (defaultBubbleRoot != null) defaultBubbleRoot.SetActive(!show);
    }
}
