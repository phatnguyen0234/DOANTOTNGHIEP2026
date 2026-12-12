using System.Collections;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Network bootstrap UI for session selection (Play Solo / Host Co-op / Join Co-op).
/// All UI elements are assigned in the Unity Inspector - NO runtime GameObject creation.
/// Complies with Rule D: No hidden runtime UI generation.
/// </summary>
public class NetworkBootstrapUI : MonoBehaviour
{
    [Header("UI Panel References (Assign in Inspector)")]
    [Tooltip("Root panel GameObject that contains all bootstrap UI elements.")]
    [SerializeField] private GameObject lobbyPanel;

    [Header("Main Menu Buttons")]
    [SerializeField] private Button playSoloButton;
    [SerializeField] private Button hostCoopButton;
    [SerializeField] private Button joinCoopButton;

    [Header("Join Code Input")]
    [SerializeField] private TMP_InputField joinCodeInput;
    [SerializeField] private Button confirmJoinButton;
    [SerializeField] private Button backFromJoinInputButton;

    [Header("Host Join Code Display")]
    [SerializeField] private GameObject joinCodeDisplayPanel;
    [SerializeField] private TMP_Text joinCodeText;
    [SerializeField] private Button copyCodeButton;
    [SerializeField] private Button disconnectButton;

    [Header("Status & Info")]
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text playerCountText;

    [Header("Optional Loading Indicator")]
    [Tooltip("Optional: GameObject with animation for loading state. Set active/inactive manually.")]
    [SerializeField] private GameObject loadingIndicator;

    private NetworkSessionService _sessionService;
    private Coroutine _statusClearRoutine;

    private void Awake()
    {
        _sessionService = NetworkSessionService.Instance != null
            ? NetworkSessionService.Instance
            : FindFirstObjectByType<NetworkSessionService>();

        if (_sessionService == null)
        {
            Debug.LogError("[NetworkBootstrapUI] NetworkSessionService not found in scene!");
            enabled = false;
            return;
        }

        // [MP-HOOK] BF-7: Main.unity was reloaded (back from an interior scene, or after Disconnect). This copy sits on the
        // duplicate NetworkSystems that NetworkSessionService destroys, so hand its fresh scene UI to the persistent instance.
        if (_sessionService.gameObject != gameObject)
        {
            NetworkBootstrapUI persistentUI = _sessionService.GetComponent<NetworkBootstrapUI>();
            if (persistentUI != null) persistentUI.AdoptSceneUI(this);
            enabled = false;
            return;
        }

        ValidateUIReferences();
        BindButtonListeners();
        SubscribeEvents();
        ShowMainMenu();
    }

    private void OnDestroy()
    {
        UnbindButtonListeners();
        UnsubscribeEvents();
    }

    /// <summary>
    /// [MP-HOOK] BF-7: Rebinds this persistent (DontDestroyOnLoad) UI to the UI objects of a freshly loaded Main.unity,
    /// then shows the in-session HUD (lobby hidden) or the main menu when no session is running.
    /// </summary>
    private void AdoptSceneUI(NetworkBootstrapUI source)
    {
        if (source == null || source == this) return;

        UnbindButtonListeners();

        lobbyPanel = source.lobbyPanel;
        playSoloButton = source.playSoloButton;
        hostCoopButton = source.hostCoopButton;
        joinCoopButton = source.joinCoopButton;
        joinCodeInput = source.joinCodeInput;
        confirmJoinButton = source.confirmJoinButton;
        backFromJoinInputButton = source.backFromJoinInputButton;
        joinCodeDisplayPanel = source.joinCodeDisplayPanel;
        joinCodeText = source.joinCodeText;
        copyCodeButton = source.copyCodeButton;
        disconnectButton = source.disconnectButton;
        statusText = source.statusText;
        playerCountText = source.playerCountText;
        loadingIndicator = source.loadingIndicator;

        BindButtonListeners();

        if (_sessionService == null || !_sessionService.IsConnected)
        {
            ShowMainMenu();
            return;
        }

        SetPanelActive(false);
        switch (_sessionService.CurrentMode)
        {
            case NetworkSessionService.SessionMode.Solo:
                ShowSoloSessionHud();
                break;
            case NetworkSessionService.SessionMode.Host:
                ShowHostJoinCode(_sessionService.CurrentJoinCode);
                break;
            case NetworkSessionService.SessionMode.Client:
                ShowClientSessionHud();
                break;
        }
        ClearStatus();

        if (_sessionService.CurrentMode != NetworkSessionService.SessionMode.Solo &&
            NetworkPlayerRegistry.Instance != null && NetworkPlayerRegistry.Instance.IsSpawned)
        {
            UpdatePlayerCountHud(NetworkPlayerRegistry.Instance.ActivePlayerCount);
        }
    }

    /// <summary>
    /// Validates that required UI references are assigned. Logs clear warnings for missing optional references.
    /// </summary>
    private void ValidateUIReferences()
    {
        bool hasErrors = false;

        if (lobbyPanel == null)
        {
            Debug.LogError("[NetworkBootstrapUI] lobbyPanel is not assigned in Inspector!");
            hasErrors = true;
        }

        if (playSoloButton == null) Debug.LogWarning("[NetworkBootstrapUI] playSoloButton not assigned - Solo mode will not work.");
        if (hostCoopButton == null) Debug.LogWarning("[NetworkBootstrapUI] hostCoopButton not assigned - Host mode will not work.");
        if (joinCoopButton == null) Debug.LogWarning("[NetworkBootstrapUI] joinCoopButton not assigned - Join mode will not work.");

        if (joinCodeInput == null) Debug.LogWarning("[NetworkBootstrapUI] joinCodeInput not assigned - Join Code input will not work.");
        if (confirmJoinButton == null) Debug.LogWarning("[NetworkBootstrapUI] confirmJoinButton not assigned - Join confirmation will not work.");
        if (backFromJoinInputButton == null) Debug.LogWarning("[NetworkBootstrapUI] backFromJoinInputButton not assigned - Back from Join input will not work.");

        if (joinCodeDisplayPanel == null) Debug.LogWarning("[NetworkBootstrapUI] joinCodeDisplayPanel not assigned - Host join code display will not work.");
        if (joinCodeText == null) Debug.LogWarning("[NetworkBootstrapUI] joinCodeText not assigned - Join code text will not display.");
        if (copyCodeButton == null) Debug.LogWarning("[NetworkBootstrapUI] copyCodeButton not assigned - Copy code button will not work.");
        if (disconnectButton == null) Debug.LogWarning("[NetworkBootstrapUI] disconnectButton not assigned - Disconnect button will not work.");

        if (statusText == null) Debug.LogWarning("[NetworkBootstrapUI] statusText not assigned - Status messages will not display.");
        if (playerCountText == null) Debug.LogWarning("[NetworkBootstrapUI] playerCountText not assigned - Player count will not display.");

        if (loadingIndicator == null) Debug.Log("[NetworkBootstrapUI] loadingIndicator not assigned (optional).");

        if (hasErrors)
        {
            enabled = false;
        }
    }

    private void BindButtonListeners()
    {
        if (playSoloButton != null) playSoloButton.onClick.AddListener(OnPlaySoloClicked);
        if (hostCoopButton != null) hostCoopButton.onClick.AddListener(OnHostCoopClicked);
        if (joinCoopButton != null) joinCoopButton.onClick.AddListener(OnJoinCoopClicked);
        if (confirmJoinButton != null) confirmJoinButton.onClick.AddListener(OnConfirmJoinClicked);
        if (backFromJoinInputButton != null) backFromJoinInputButton.onClick.AddListener(OnBackFromJoinInputClicked);
        if (copyCodeButton != null) copyCodeButton.onClick.AddListener(OnCopyCodeClicked);
        if (disconnectButton != null) disconnectButton.onClick.AddListener(OnDisconnectClicked);
    }

    private void UnbindButtonListeners()
    {
        if (playSoloButton != null) playSoloButton.onClick.RemoveListener(OnPlaySoloClicked);
        if (hostCoopButton != null) hostCoopButton.onClick.RemoveListener(OnHostCoopClicked);
        if (joinCoopButton != null) joinCoopButton.onClick.RemoveListener(OnJoinCoopClicked);
        if (confirmJoinButton != null) confirmJoinButton.onClick.RemoveListener(OnConfirmJoinClicked);
        if (backFromJoinInputButton != null) backFromJoinInputButton.onClick.RemoveListener(OnBackFromJoinInputClicked);
        if (copyCodeButton != null) copyCodeButton.onClick.RemoveListener(OnCopyCodeClicked);
        if (disconnectButton != null) disconnectButton.onClick.RemoveListener(OnDisconnectClicked);
    }

    private void SubscribeEvents()
    {
        NetworkSessionService.OnSessionModeChanged += OnSessionModeChanged;
        NetworkSessionService.OnJoinCodeGenerated += OnJoinCodeGenerated;
        NetworkSessionService.OnLocalClientConnected += OnLocalClientConnected;
        NetworkSessionService.OnLocalClientDisconnected += OnLocalClientDisconnected;
        NetworkPlayerRegistry.OnPlayerCountChanged += OnPlayerCountChanged;
    }

    private void UnsubscribeEvents()
    {
        NetworkSessionService.OnSessionModeChanged -= OnSessionModeChanged;
        NetworkSessionService.OnJoinCodeGenerated -= OnJoinCodeGenerated;
        NetworkSessionService.OnLocalClientConnected -= OnLocalClientConnected;
        NetworkSessionService.OnLocalClientDisconnected -= OnLocalClientDisconnected;
        NetworkPlayerRegistry.OnPlayerCountChanged -= OnPlayerCountChanged;
    }

    // ==================== UI State Management ====================

    private void ShowMainMenu()
    {
        SetPanelActive(true);
        SetButtonsActive(true, true, true);
        SetJoinInputActive(false);
        SetJoinCodeDisplayActive(false);
        SetLoadingActive(false);
        if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(true);
        UpdatePlayerCountHud(0);
        ClearStatus();
    }

    private void ShowJoinCodeInput()
    {
        SetButtonsActive(false, false, false);
        SetJoinInputActive(true);
        SetJoinCodeDisplayActive(false);
        SetLoadingActive(false);
        if (joinCodeInput != null) joinCodeInput.text = "";
        ClearStatus();
    }

    private void ShowHostJoinCode(string joinCode)
    {
        SetButtonsActive(false, false, false);
        SetJoinInputActive(false);
        SetJoinCodeDisplayActive(true);
        SetLoadingActive(false);
        if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(true);
        if (joinCode == "LOCAL")
        {
            if (joinCodeText != null) joinCodeText.text = "LOCAL (127.0.0.1:7777)";
            SetStatus("Hosting locally. Join with LOCAL from another MPPM instance.", Color.green);
        }
        else
        {
            if (joinCodeText != null) joinCodeText.text = $"JOIN CODE: {joinCode}";
            SetStatus($"Hosting! Share this code with friends:\n{joinCode}", Color.green);
        }
    }

    private void ShowSoloSessionHud()
    {
        SetJoinInputActive(false);
        SetJoinCodeDisplayActive(true);
        SetLoadingActive(false);
        if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(false);
        if (joinCodeText != null) joinCodeText.text = "MODE: SOLO";
        UpdatePlayerCountHud(1);
    }

    private void ShowClientSessionHud()
    {
        SetJoinInputActive(false);
        SetLoadingActive(false);
        SetJoinCodeDisplayActive(true);

        string code = _sessionService != null ? _sessionService.CurrentJoinCode : null;
        if (string.Equals(code, "LOCAL", StringComparison.OrdinalIgnoreCase))
        {
            if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(false);
            if (joinCodeText != null) joinCodeText.text = "LOCAL (127.0.0.1:7777)";
        }
        else
        {
            bool hasCode = !string.IsNullOrEmpty(code);
            if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(hasCode);
            if (joinCodeText != null) joinCodeText.text = hasCode ? $"JOIN CODE: {code}" : "CONNECTED";
        }
    }

    private void UpdatePlayerCountHud(int count)
    {
        if (playerCountText == null) return;

        int clamped = Mathf.Clamp(count, 0, NetworkPlayerRegistry.MaxPlayers);
        playerCountText.text = $"Players: {clamped}/{NetworkPlayerRegistry.MaxPlayers}";
    }

    private void ShowLoading(string message)
    {
        SetButtonsActive(false, false, false);
        SetJoinInputActive(false);
        SetJoinCodeDisplayActive(false);
        SetLoadingActive(true);
        SetStatus(message, Color.yellow);
    }

    private void SetPanelActive(bool active)
    {
        if (lobbyPanel != null) lobbyPanel.SetActive(active);
    }

    private void SetButtonsActive(bool playSolo, bool hostCoop, bool joinCoop)
    {
        if (playSoloButton != null) playSoloButton.gameObject.SetActive(playSolo);
        if (hostCoopButton != null) hostCoopButton.gameObject.SetActive(hostCoop);
        if (joinCoopButton != null) joinCoopButton.gameObject.SetActive(joinCoop);
    }

    private void SetSessionButtonsInteractable(bool interactable)
    {
        if (playSoloButton != null) playSoloButton.interactable = interactable;
        if (hostCoopButton != null) hostCoopButton.interactable = interactable;
        if (joinCoopButton != null) joinCoopButton.interactable = interactable;
        if (confirmJoinButton != null) confirmJoinButton.interactable = interactable;
        if (backFromJoinInputButton != null) backFromJoinInputButton.interactable = interactable;
        if (copyCodeButton != null) copyCodeButton.interactable = interactable;
        if (disconnectButton != null) disconnectButton.interactable = interactable;
    }

    private void SetJoinInputActive(bool active)
    {
        if (joinCodeInput != null) joinCodeInput.gameObject.SetActive(active);
        if (confirmJoinButton != null) confirmJoinButton.gameObject.SetActive(active);
        if (backFromJoinInputButton != null) backFromJoinInputButton.gameObject.SetActive(active);
    }

    private void SetJoinCodeDisplayActive(bool active)
    {
        if (joinCodeDisplayPanel != null) joinCodeDisplayPanel.SetActive(active);
    }

    private void SetLoadingActive(bool active)
    {
        if (loadingIndicator != null) loadingIndicator.SetActive(active);
    }

    private void SetStatus(string message, Color color)
    {
        if (statusText != null)
        {
            statusText.text = message;
            statusText.color = color;
        }
        if (_statusClearRoutine != null) StopCoroutine(_statusClearRoutine);
        _statusClearRoutine = StartCoroutine(ClearStatusAfterDelay(5f));
    }

    private void ClearStatus()
    {
        if (statusText != null) statusText.text = "";
        if (_statusClearRoutine != null) { StopCoroutine(_statusClearRoutine); _statusClearRoutine = null; }
    }

    private IEnumerator ClearStatusAfterDelay(float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        ClearStatus();
    }

    // ==================== Button Handlers ====================

    private async void OnPlaySoloClicked()
    {
        if (playSoloButton == null) return;
        SetSessionButtonsInteractable(false);
        ShowLoading("Starting Solo session...");
        try
        {
            if (!await _sessionService.StartSoloAsync())
            {
                ShowMainMenu();
                SetStatus("Failed to start Solo session", Color.red);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkBootstrapUI] Failed to start Solo session: {e.Message}");
            ShowMainMenu();
            SetStatus("Failed to start Solo session", Color.red);
        }
        finally
        {
            SetSessionButtonsInteractable(true);
        }
    }

    private async void OnHostCoopClicked()
    {
        if (hostCoopButton == null) return;
        SetSessionButtonsInteractable(false);
        ShowLoading("Creating Relay allocation...");
        try
        {
            if (!await _sessionService.StartHostAsync())
            {
                ShowMainMenu();
                SetStatus("Failed to start Host (check internet)", Color.red);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkBootstrapUI] Failed to start Host: {e.Message}");
            ShowMainMenu();
            SetStatus("Failed to start Host (check internet)", Color.red);
        }
        finally
        {
            SetSessionButtonsInteractable(true);
        }
    }

    private void OnJoinCoopClicked()
    {
        if (joinCoopButton == null) return;
        ShowJoinCodeInput();
    }

    private async void OnConfirmJoinClicked()
    {
        if (confirmJoinButton == null || joinCodeInput == null) return;

        string code = joinCodeInput.text?.Trim().ToUpperInvariant() ?? "";
        bool isLocal = code == "LOCAL";
        if (!isLocal && (string.IsNullOrEmpty(code) || code.Length != 6))
        {
            SetStatus("Enter LOCAL or a valid 6-character Join Code", Color.red);
            return;
        }

        SetSessionButtonsInteractable(false);
        ShowLoading($"Joining session {code}...");
        try
        {
            if (!await _sessionService.StartClientAsync(code))
            {
                ShowJoinCodeInput();
                SetStatus("Failed to join (invalid code or host offline)", Color.red);
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkBootstrapUI] Failed to join session: {e.Message}");
            ShowJoinCodeInput();
            SetStatus("Failed to join (invalid code or host offline)", Color.red);
        }
        finally
        {
            SetSessionButtonsInteractable(true);
        }
    }

    private void OnBackFromJoinInputClicked()
    {
        ShowMainMenu();
    }

    private void OnCopyCodeClicked()
    {
        if (copyCodeButton == null || _sessionService == null) return;

        if (!string.IsNullOrEmpty(_sessionService.CurrentJoinCode))
        {
            GUIUtility.systemCopyBuffer = _sessionService.CurrentJoinCode;
            SetStatus($"Copied '{_sessionService.CurrentJoinCode}' to clipboard!", Color.cyan);
        }
    }

    private async void OnDisconnectClicked()
    {
        if (disconnectButton == null || _sessionService == null) return;
        SetSessionButtonsInteractable(false);
        try
        {
            await _sessionService.ShutdownAsync();
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkBootstrapUI] Failed to disconnect session: {e.Message}");
            SetStatus("Failed to disconnect session", Color.red);
        }
        finally
        {
            SetSessionButtonsInteractable(true);
        }
    }

    // ==================== Event Handlers ====================

    private void OnSessionModeChanged(NetworkSessionService.SessionMode mode)
    {
        Debug.Log($"[NetworkBootstrapUI] Session mode changed: {mode}");
        switch (mode)
        {
            case NetworkSessionService.SessionMode.Solo:
                ShowSoloSessionHud();
                break;
            case NetworkSessionService.SessionMode.Host:
                break;
            case NetworkSessionService.SessionMode.Client:
                if (_sessionService.CurrentJoinCode == "LOCAL")
                {
                    SetJoinInputActive(false);
                    SetJoinCodeDisplayActive(true);
                    SetLoadingActive(false);
                    if (copyCodeButton != null) copyCodeButton.gameObject.SetActive(false);
                    if (joinCodeText != null) joinCodeText.text = "LOCAL (127.0.0.1:7777)";
                    SetStatus("Connecting to local host...", Color.yellow);
                }
                else
                {
                    ShowLoading("Connecting to host...");
                }
                break;
            case NetworkSessionService.SessionMode.Offline:
                ShowMainMenu();
                break;
        }
    }

    private void OnJoinCodeGenerated(string joinCode)
    {
        Debug.Log($"[NetworkBootstrapUI] Join code generated: {joinCode}");
        ShowHostJoinCode(joinCode);
    }

    private void OnLocalClientConnected(ulong clientId)
    {
        Debug.Log($"[NetworkBootstrapUI] Local client connected: {clientId}");
        SetPanelActive(false);
        ClearStatus();

        if (_sessionService != null)
        {
            if (_sessionService.CurrentMode == NetworkSessionService.SessionMode.Solo)
            {
                ShowSoloSessionHud();
                return;
            }
            if (_sessionService.CurrentMode == NetworkSessionService.SessionMode.Client)
            {
                ShowClientSessionHud();
            }
        }

        if (NetworkPlayerRegistry.Instance != null && NetworkPlayerRegistry.Instance.IsSpawned)
        {
            UpdatePlayerCountHud(NetworkPlayerRegistry.Instance.ActivePlayerCount);
        }
    }

    private void OnPlayerCountChanged(int count)
    {
        if (_sessionService != null && _sessionService.CurrentMode == NetworkSessionService.SessionMode.Solo)
        {
            UpdatePlayerCountHud(1);
            return;
        }
        UpdatePlayerCountHud(count);
    }

    private void OnLocalClientDisconnected(ulong clientId)
    {
        Debug.Log($"[NetworkBootstrapUI] Local client disconnected: {clientId}");
        ShowMainMenu();
        SetStatus("Disconnected from session", Color.red);
    }
}