using System;
using TMPro;
using UnityEngine;

public class FarmStore : MonoBehaviour
{
    [SerializeField] private GameObject messagePanel;
    [SerializeField] private TextMeshProUGUI textMeshProGui;
    [SerializeField] private GameObject shopUI;

    string[] messages = new string[] { "xin chao, rat vui duoc gap ban", "Hom nay, ban muon mua gi nao?" };


    private bool isMessage = false;
    private int currentMessage = 0;

    private void Awake()
    {
        messagePanel.SetActive(false);
        shopUI.SetActive(false);
    }

    private void Update()
    {
        // [MP-HOOK] Gate clicks that advance the store interaction.
        if (isMessage && GameplayInputGate.CanRead && Input.GetMouseButtonDown(0))
        {
            currentMessage++;
            Show();
        }
    }

    private void Show()
    {
        if (currentMessage < messages.Length) textMeshProGui.text = messages[currentMessage];
        else
        {
            messagePanel.SetActive(false);
            shopUI.SetActive(true);
        }
    }

    // [MP-HOOK] BF-13: players share the store in co-op; only the local player's avatar opens / closes this machine's shop UI.
    private static bool IsLocalPlayer(Collision2D collision)
    {
        return PlayerMovement.instance == null || collision.gameObject.GetComponentInParent<PlayerMovement>() == PlayerMovement.instance;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (!IsLocalPlayer(collision)) return;
        if(collision.gameObject.CompareTag("Player") && !isMessage)
        {
            isMessage = true;
            messagePanel.SetActive(true);
            textMeshProGui.text = messages[0];
        }
    }

    private void OnCollisionExit2D(Collision2D collision)
    {
        if (!IsLocalPlayer(collision)) return;
        if (collision.gameObject.CompareTag("Player"))
        {
            messagePanel.SetActive(false);
            shopUI.SetActive(false);
            isMessage = false;
            currentMessage = 0;
        }
    }
}
