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

    private NetworkManager _networkManager;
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
    }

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
        if (clientId == NetworkManager.Singleton.LocalClientId)
        {
            OnLocalClientConnected?.Invoke(clientId);
            Debug.Log($"[NetworkSession] Local client connected: {clientId} (Mode: {CurrentMode})");
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (clientId == NetworkManager.Singleton.LocalClientId)
        {
            OnLocalClientDisconnected?.Invoke(clientId);
            Debug.Log($"[NetworkSession] Local client disconnected: {clientId}");
        }
    }

    /// <summary>
    /// Start Play Solo mode (127.0.0.1 listen server). No internet required.
    /// </summary>
    public async Task<bool> StartSoloAsync()
    {
        if (IsConnected) await ShutdownAsync();

        CurrentMode = SessionMode.Solo;
        OnSessionModeChanged?.Invoke(CurrentMode);

        // Bind to localhost only
        _transport.SetConnectionData("127.0.0.1", 7777, "127.0.0.1");

        _networkManager.StartHost();
        Debug.Log("[NetworkSession] Started Solo mode (127.0.0.1:7777)");

        // Load main gameplay scene if not already loaded
        await EnsureGameplaySceneLoaded();
        return true;
    }

    /// <summary>
    /// Start Host Co-op mode via Unity Relay. Generates a 6-character Join Code.
    /// </summary>
    public async Task<bool> StartHostAsync()
    {
        if (IsConnected) await ShutdownAsync();

        try
        {
            await EnsureSignedInAsync();

            // Allocate Relay allocation for maxPlayers - 1 (host doesn't count as connection)
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
            string joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);

            // Configure transport with Relay data (modern UTP 2.x API)
            _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));

            CurrentMode = SessionMode.Host;
            CurrentJoinCode = joinCode;
            OnSessionModeChanged?.Invoke(CurrentMode);
            OnJoinCodeGenerated?.Invoke(joinCode);

            _networkManager.StartHost();
            Debug.Log($"[NetworkSession] Started Host mode via Relay. Join Code: {joinCode}");

            await EnsureGameplaySceneLoaded();
            return true;
        }
        catch (Exception e)
        {
            if (e is ServicesInitializationException ||
                e is AuthenticationException ||
                e is RelayServiceException ||
                e is RequestFailedException)
            {
                Debug.LogWarning($"[NetworkSession] Relay host unavailable; starting local host instead: {e.Message}");
                return await FallbackToLocalHostAsync();
            }

            Debug.LogError($"[NetworkSession] Failed to start Host: {e.Message}");
            CurrentMode = SessionMode.Offline;
            CurrentJoinCode = null;
            OnSessionModeChanged?.Invoke(CurrentMode);
            return false;
        }
    }

    /// <summary>
    /// Starts a local or Relay client session.
    /// </summary>
    public async Task<bool> StartClientAsync(string joinCode)
    {
        if (IsConnected) await ShutdownAsync();

        joinCode = joinCode?.Trim();
        if (string.Equals(joinCode, "LOCAL", StringComparison.OrdinalIgnoreCase))
        {
            _transport.SetConnectionData("127.0.0.1", 7777);
            CurrentMode = SessionMode.Client;
            CurrentJoinCode = "LOCAL";
            OnSessionModeChanged?.Invoke(CurrentMode);
            _networkManager.StartClient();
            Debug.Log("[NetworkSession] Started LOCAL client");
            await EnsureGameplaySceneLoaded();
            return true;
        }

        if (string.IsNullOrWhiteSpace(joinCode) || joinCode.Length != 6)
        {
            Debug.LogError("[NetworkSession] Invalid Join Code (must be 6 characters)");
            return false;
        }

        try
        {
            await EnsureSignedInAsync();

            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(joinCode.ToUpperInvariant());
            _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));

            CurrentMode = SessionMode.Client;
            CurrentJoinCode = joinCode.ToUpperInvariant();
            OnSessionModeChanged?.Invoke(CurrentMode);

            _networkManager.StartClient();
            Debug.Log($"[NetworkSession] Joining session with Join Code: {joinCode}");
            await EnsureGameplaySceneLoaded();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkSession] Failed to join: {e.Message}");
            CurrentMode = SessionMode.Offline;
            OnSessionModeChanged?.Invoke(CurrentMode);
            return false;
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

    private async Task<bool> FallbackToLocalHostAsync()
    {
        try
        {
            _transport.SetConnectionData("127.0.0.1", 7777);
            CurrentMode = SessionMode.Host;
            CurrentJoinCode = "LOCAL";
            OnSessionModeChanged?.Invoke(CurrentMode);
            OnJoinCodeGenerated?.Invoke("LOCAL");
            _networkManager.StartHost();
            await EnsureGameplaySceneLoaded();
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[NetworkSession] Failed to start local fallback host: {e.Message}");
            CurrentMode = SessionMode.Offline;
            CurrentJoinCode = null;
            OnSessionModeChanged?.Invoke(CurrentMode);
            return false;
        }
    }

    /// <summary>
    /// Shutdown current session and return to offline.
    /// </summary>
    public async Task ShutdownAsync()
    {
        // [MP-HOOK] Save game state BEFORE NetworkManager.Shutdown() despawns Player_Network.
        if (IsHost && SaveManager.Instance != null)
        {
            SaveManager.Instance.SaveGame();
        }

        if (_networkManager != null && _networkManager.IsListening)
        {
            _networkManager.Shutdown();
        }

        CurrentMode = SessionMode.Offline;
        CurrentJoinCode = null;
        OnSessionModeChanged?.Invoke(CurrentMode);

        // Wait a frame for cleanup
        await Task.Yield();
        Debug.Log("[NetworkSession] Session shutdown complete");
    }

    private async Task EnsureGameplaySceneLoaded()
    {
        // Main scene is index 0 in build settings
        if (!SceneManager.GetSceneByBuildIndex(0).isLoaded)
        {
            await SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
        }
    }

    private void OnDestroy()
    {
        if (_networkManager != null)
        {
            _networkManager.ConnectionApprovalCallback -= HandleConnectionApproval;
            _networkManager.OnClientConnectedCallback -= OnClientConnected;
            _networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
    }
}