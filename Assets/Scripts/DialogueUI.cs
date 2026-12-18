using System;
using TMPro;
using UnityEngine;

public class DialogueUI : MonoBehaviour
{
    public static DialogueUI instance;
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text contentText;
    [SerializeField] private KeyCode nextKey;
    private string[] lines;
    private int index;
    private Action onFinished;
    private int openedFrame;
    //Image
    //Text
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Awake()
    {
        instance = this;
        dialoguePanel.SetActive(false);
    }

    internal void ShowDialogue(string npcName, string[] lines, Action onDialogueFinished)
    {
        this.lines = lines;
        index = 0;
        onFinished = onDialogueFinished;
        openedFrame = Time.frameCount;
        nameText.text = npcName;
        contentText.text = lines[index];
        dialoguePanel.SetActive(true);
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = true;
    }

    private void Update()
    {
        if (!dialoguePanel.activeSelf || Time.frameCount == openedFrame) return;
        // [MP-HOOK] Gate the world dialogue shortcut.
        if (GameplayInputGate.CanRead && Input.GetKeyDown(nextKey))
        {
            index++;
            if (index < lines.Length)
            {
                contentText.text = lines[index];
            }
            else Close();
        }
    }

    private void Close()
    {
        dialoguePanel.SetActive(false);
        if (PlayerMovement.instance != null) PlayerMovement.instance.isCutSceneLoaded = false;
        onFinished?.Invoke();
    }
}
