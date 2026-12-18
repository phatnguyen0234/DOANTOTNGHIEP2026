using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Networking.Transport.Relay;

/// <summary>
/// Core networking session manager for 4-player co-op listen server.
/// Supports three modes: Play Solo (127.0.0.1), Host Co-op (Relay + Join Code), Join Co-op (Relay + Join Code).
/// Enforces Windows 64-bit stability: runInBackground, 60 FPS / 60 Hz tick rate.
/// </summary>
public class NetworkSessionService : MonoBehaviour
{
    public enum SessionMode
    {
        Offline,
        Solo,           // 127.0.0.1 listen server (no internet required)
        Host,           // Relay host (internet required, generates Join Code)
        Client          // Relay client (internet required, joins via Join Code)
    }

    [Header("Configuration")]
    [Tooltip("Maximum number of players (including host). Stardew Valley style = 4.")]
    [SerializeField, Min(2), Range(2, 4)] private int maxPlayers = 4;

    [Tooltip("Target frame rate for smooth 60Hz simulation. Set to 0 to use vSync.")]
    [SerializeField, Min(0)] private int targetFrameRate = 60;

    [Tooltip("Network tick rate (simulation steps per second). 60 for smooth movement.")]
    [SerializeField, Min(10), Range(10, 120)] private int networkTickRate = 60;

    // Events
    /// <summary>Fired when session mode changes (Offline/Solo/Host/Client).</summary>
    public static event Action<SessionMode> OnSessionModeChanged;
    /// <summary>Fired when Host generates a Relay Join Code (6 characters).</summary>
    public static event Action<string> OnJoinCodeGenerated;
    /// <summary>Fired when local client successfully connects and receives a clientId.</summary>
    public static event Action<ulong> OnLocalClientConnected;
    /// <summary>Fired when local client disconnects from the session.</summary>
    public static event Action<ulong> OnLocalClientDisconnected;
    /// <summary>Fired during connection approval; subscribe to implement custom approval logic.</summary>
    public static event Action<NetworkManager.ConnectionApprovalRequest, NetworkManager.ConnectionApprovalResponse> OnConnectionApproval;

    public static NetworkSessionService Instance { get; private set; }
    public SessionMode CurrentMode { get; private set; } = SessionMode.Offline;
    public string CurrentJoinCode { get; private set; }
    public bool IsHost => CurrentMode == SessionMode.Host || CurrentMode == SessionMode.Solo;
    public bool IsClient => CurrentMode == SessionMode.Client;
    public bool IsSolo => CurrentMode == SessionMode.Solo;
    public bool IsConnected => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    public bool IsSessionReady => CurrentMode != SessionMode.Offline &&
                                  _networkManager != null && _networkManager.IsListening &&
                                  _networkManager.IsConnectedClient && !_networkManager.ShutdownInProgress;
    internal int ReadyFrame { get; private set; }
    public static bool CanAdvanceWorldTime => Instance != null && Instance.IsSessionReady &&
                                              Instance._networkManager.IsServer;

    private NetworkManager _networkManager;
    private TaskCompletionSource<bool> _localConnection;
    private bool _starting;
    private bool _startCancelled;
    private AsyncOperation _mainSceneLoad;
    private bool _quitting;
    private bool _reloadLobbyScene;
    private UnityTransport _transport;
    private static Task _servicesInitializationTask;
    private static Task _signInTask;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        _networkManager = GetComponent<NetworkManager>();
        if (_networkManager == null)
        {
            _networkManager = gameObject.AddComponent<NetworkManager>();
        }

        _transport = _networkManager.GetComponent<UnityTransport>();
        if (_transport == null)
        {
            _transport = gameObject.AddComponent<UnityTransport>();
        }

        ConfigureNetworkManager();
        ApplyWindowsStabilitySettings();
    }

    private void ConfigureNetworkManager()
    {
        // Basic NetworkManager config
        _networkManager.NetworkConfig.ConnectionApproval = true;
        //_networkManager.NetworkConfig.PlayerPrefab = null; // We'll assign via PlayerNetworkAvatar
        _networkManager.NetworkConfig.NetworkTransport = _transport;
        _networkManager.NetworkConfig.TickRate = (uint)networkTickRate;

        // Connection approval callback
        _networkManager.ConnectionApprovalCallback += HandleConnectionApproval;

        // Client callbacks
        _networkManager.OnClientConnectedCallback += OnClientConnected;
        _networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        _networkManager.OnClientStopped += OnClientStopped;
    }

    // Sample before normal UI updates so an Escape or submit can end focus without exposing that frame to gameplay.
    private void Update() => GameplayInputGate.ObserveTextFocus();

    private void ApplyWindowsStabilitySettings()
    {
        // Windows 64-bit: prevent network freeze when unfocused
        Application.runInBackground = true;

        // Smooth 60 FPS / 60Hz pacing
        if (targetFrameRate > 0)
        {
            Application.targetFrameRate = targetFrameRate;
            QualitySettings.vSyncCount = 0;
        }
        else
        {
            QualitySettings.vSyncCount = 1;
        }
    }

    private void HandleConnectionApproval(
        NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        // Allow up to maxPlayers (including host)
        if (NetworkManager.Singleton.ConnectedClients.Count >= maxPlayers)
        {
            response.Approved = false;
            response.Reason = "Server full (max 4 players)";
            return;
        }

        // [MP-HOOK] BF-11: avatars are spawned by NetworkPlayerRegistry, which only exists in Main.unity. A client joining while the
        // host is inside the house/mine would get no avatar and would block the host's way back (scene changes need the host alone).
        if (request.ClientNetworkId != NetworkManager.ServerClientId &&
            (NetworkPlayerRegistry.Instance == null || !NetworkPlayerRegistry.Instance.IsSpawned))
        {
            response.Approved = false;
            response.Reason = "The host is inside a building or the mine. Try again when they are back on the farm.";
            return;
        }

        response.Approved = true;
        response.CreatePlayerObject = false; // We spawn via PlayerNetworkAvatar
        response.Pending = false;

        OnConnectionApproval?.Invoke(request, response);
    }

    private void OnClientConnected(ulong clientId)
    {
        if (clientId == _networkManager.LocalClientId)
        {
            _localConnection?.TrySetResult(true);
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (clientId != _networkManager.LocalClientId) return;

        _localConnection?.TrySetResult(false);
        if (CurrentMode == SessionMode.Offline) return;

        ResetSession();
        OnLocalClientDisconnected?.Invoke(clientId);
    }

    private async void OnClientStopped(bool _)
    {
        _localConnection?.TrySetResult(false);
        ResetSession();

        if (_reloadLobbyScene)
        {
            // Let NGO finish its stop callbacks before replacing the scene.
            await Task.Yield();
            if (this != null && !_quitting) await EnsureGameplaySceneLoaded();
        }
    }

    public Task<bool> StartSoloAsync() => StartSessionAsync(SessionMode.Solo);

    public Task<bool> StartHostAsync() => StartSessionAsync(SessionMode.Host);

    public Task<bool> StartClientAsync(string joinCode)
    {
        joinCode = joinCode?.Trim().ToUpperInvariant();
        if (joinCode != "LOCAL" && (joinCode == null || joinCode.Length != 6))
        {
            Debug.LogError("[NetworkSession] Invalid Join Code (must be 6 characters)");
            return Task.FromResult(false);
        }

        return StartSessionAsync(SessionMode.Client, joinCode);
    }

    private async Task<bool> StartSessionAsync(SessionMode mode, string joinCode = null)
    {
        if (_starting) return false;
        _starting = true;
        _startCancelled = false;
        try
        {
            if (IsConnected || _networkManager.ShutdownInProgress)
            {
                await StopSessionAsync(save: true);
            }

            await EnsureGameplaySceneLoaded();
            if (_startCancelled) return false;
            joinCode = await ConfigureTransportAsync(mode, joinCode);
            if (_startCancelled) return false;

            // Host connects inside StartHost. Remote clients connect after NGO scene synchronization.
            _localConnection = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool listening = mode == SessionMode.Client ? _networkManager.StartClient() : _networkManager.StartHost();
            if (!listening || !await _localConnection.Task || _startCancelled ||
                !_networkManager.IsConnectedClient || _networkManager.ShutdownInProgress)
            {
                await StopSessionAsync(save: false);
                return false;
            }

            CurrentJoinCode = joinCode;
            ReadyFrame = Time.frameCount;
            CurrentMode = mode;
            OnSessionModeChanged?.Invoke(mode);
            if (mode == SessionMode.Host) OnJoinCodeGenerated?.Invoke(joinCode);
            OnLocalClientConnected?.Invoke(_networkManager.LocalClientId);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkSession] Failed to start {mode}: {e.Message}");
            await StopSessionAsync(save: false);
            return false;
        }
        finally
        {
            _localConnection = null;
            _starting = false;
        }
    }

    private async Task<string> ConfigureTransportAsync(SessionMode mode, string joinCode)
    {
        if (mode == SessionMode.Solo)
        {
            _transport.SetConnectionData(true, "127.0.0.1", 7777, "127.0.0.1");
            return null;
        }

        if (joinCode == "LOCAL")
        {
            _transport.SetConnectionData("127.0.0.1", 7777);
            return joinCode;
        }

        try
        {
            await EnsureSignedInAsync();
            if (_startCancelled) return null;

            if (mode == SessionMode.Host)
            {
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
                if (_startCancelled) return null;
                joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                if (_startCancelled) return null;

                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            }
            else
            {
                JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode);
                if (_startCancelled) return null;

                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            }

            return joinCode;
        }
        catch (Exception e) when (mode == SessionMode.Host &&
            (e is ServicesInitializationException || e is AuthenticationException ||
             e is RelayServiceException || e is RequestFailedException))
        {
            if (_startCancelled) return null;
            Debug.LogWarning($"[NetworkSession] Relay host unavailable; starting local host instead: {e.Message}");
            _transport.SetConnectionData("127.0.0.1", 7777);
            return "LOCAL";
        }
    }

    /// <summary>
    /// Joins a session using a local address or Relay join code.
    /// </summary>
    public Task<bool> JoinAsync(string joinCode)
    {
        return StartClientAsync(joinCode);
    }

    private static InitializationOptions GetInitializationOptions()
    {
        var options = new InitializationOptions();
#if UNITY_EDITOR
        options.SetProfile($"mp_{System.Diagnostics.Process.GetCurrentProcess().Id}");
#endif
        return options;
    }

    private static async Task EnsureSignedInAsync()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            if (_servicesInitializationTask == null ||
                _servicesInitializationTask.IsFaulted ||
                _servicesInitializationTask.IsCanceled)
            {
                _servicesInitializationTask = UnityServices.InitializeAsync(GetInitializationOptions());
            }

            await _servicesInitializationTask;
        }

        if (AuthenticationService.Instance.IsSignedIn) return;

        if (_signInTask == null)
        {
            _signInTask = AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        try
        {
            await _signInTask;
        }
        catch
        {
            _signInTask = null;
            throw;
        }
    }

    /// <summary>Stops the current session or cancels its startup and returns to the lobby.</summary>
    public Task ShutdownAsync()
    {
        _startCancelled = true;
        _localConnection?.TrySetResult(false);
        return StopSessionAsync(save: true);
    }

    private async Task StopSessionAsync(bool save)
    {
        bool saveHost = save && CanAdvanceWorldTime && SaveManager.Instance != null;
        try
        {
            if (saveHost) SaveManager.Instance.SaveGame();
        }
        finally
        {
            ResetSession();
            if (_networkManager != null && _networkManager.IsListening && !_networkManager.ShutdownInProgress)
            {
                _networkManager.Shutdown();
            }

            while (_networkManager != null && (_networkManager.IsListening || _networkManager.ShutdownInProgress))
            {
                await Task.Yield();
            }

            if (this != null) await EnsureGameplaySceneLoaded();
        }
    }

    private void ResetSession()
    {
        CurrentJoinCode = null;
        if (CurrentMode == SessionMode.Offline) return;

        // Reload Main after teardown so the next lobby uses load values and old scene coroutines are discarded.
        _reloadLobbyScene = true;
        CurrentMode = SessionMode.Offline;
        OnSessionModeChanged?.Invoke(CurrentMode);
    }

    private async Task EnsureGameplaySceneLoaded()
    {
        // Main scene is index 0 in build settings.
        if (_mainSceneLoad != null && !_mainSceneLoad.isDone)
        {
            await _mainSceneLoad;
            return;
        }
        if (_reloadLobbyScene || !SceneManager.GetSceneByBuildIndex(0).isLoaded)
        {
            _reloadLobbyScene = false;
            _mainSceneLoad = SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
            await _mainSceneLoad;
        }
    }

    private void OnApplicationQuit() => _quitting = true;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        _startCancelled = true;
        _localConnection?.TrySetResult(false);
        if (_networkManager != null)
        {
            _networkManager.ConnectionApprovalCallback -= HandleConnectionApproval;
            _networkManager.OnClientConnectedCallback -= OnClientConnected;
            _networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            _networkManager.OnClientStopped -= OnClientStopped;
        }
    }
}