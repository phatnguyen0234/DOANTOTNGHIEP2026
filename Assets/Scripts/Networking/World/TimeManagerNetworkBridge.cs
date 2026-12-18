using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-authoritative network bridge for TimeManager (S4-T1).
/// Syncs in-game clock/day/season to all clients and coordinates multi-player Sleep Votes
/// (ReadyCount / ActivePlayerCount) plus 02:00 AM auto-pass-out.
/// </summary>
public class TimeManagerNetworkBridge : NetworkBehaviour
{
    public static TimeManagerNetworkBridge Instance { get; private set; }

    [Header("Sleep & Sync Settings")]
    [Tooltip("Hour after midnight (02:00 AM = 2.0) when all players auto-pass-out to the next morning.")]
    [SerializeField] private float _autoPassOutHour = 2f;

    [Tooltip("Interval in seconds between server clock NetworkVariable sync updates.")]
    [SerializeField, Min(0.05f)] private float _clockSyncInterval = 0.1f;

    [Tooltip("Seconds the server waits after every player is in bed before changing the day, so all screens can fade to black first (Bed fade + black screen = 1 + 1.5).")]
    [SerializeField, Min(0f)] private float _sleepFadeOutSeconds = 2.5f;

    private readonly NetworkVariable<float> _syncedHour = new NetworkVariable<float>(
        6f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> _syncedTotalDays = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> _sleepVoteReadyCount = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> _sleepVoteRequiredCount = new NetworkVariable<int>(
        1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly HashSet<ulong> _votedClientIds = new();
    private float _clockSyncTimer;
    private bool _isAdvancingSleep;
    private Coroutine _pendingSleepRoutine;

    /// <summary>
    /// Fired on Server and Clients whenever the sleep vote counts change: (readyCount, requiredCount).
    /// </summary>
    public static event Action<int, int> OnSleepVoteChanged;

    /// <summary>
    /// Fired on every client when all players are in bed: start fading the screen to black (BF-12).
    /// </summary>
    public static event Action OnSleepStarted;

    /// <summary>
    /// Fired on every client after the server moved the world to the next morning (vote or 02:00 AM pass-out) (BF-12).
    /// </summary>
    public static event Action OnSleepCompleted;

    public int SleepVoteReadyCount => _sleepVoteReadyCount.Value;
    public int SleepVoteRequiredCount => _sleepVoteRequiredCount.Value;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        _syncedHour.OnValueChanged += HandleSyncedHourChanged;
        _syncedTotalDays.OnValueChanged += HandleSyncedTotalDaysChanged;
        _sleepVoteReadyCount.OnValueChanged += HandleSleepVoteCountChanged;
        _sleepVoteRequiredCount.OnValueChanged += HandleSleepVoteCountChanged;

        if (IsServer)
        {
            TimeManager tm = TimeManager.Instance;
            if (tm != null)
            {
                _syncedHour.Value = tm.currentHour;
                _syncedTotalDays.Value = tm.totalDaysElapsed;
            }

            _votedClientIds.Clear();
            _sleepVoteReadyCount.Value = 0;
            _sleepVoteRequiredCount.Value = GetActivePlayerCount();

            NetworkPlayerRegistry.OnPlayerCountChanged += HandlePlayerCountChanged;
            if (NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            }
        }
        else
        {
            NetworkSessionService.OnLocalClientConnected += HandleLocalClientConnected;
            ApplyClientTime(invokeNewDayEvent: false);
        }

        OnSleepVoteChanged?.Invoke(_sleepVoteReadyCount.Value, _sleepVoteRequiredCount.Value);
    }

    public override void OnNetworkDespawn()
    {
        NetworkSessionService.OnLocalClientConnected -= HandleLocalClientConnected;
        _syncedHour.OnValueChanged -= HandleSyncedHourChanged;
        _syncedTotalDays.OnValueChanged -= HandleSyncedTotalDaysChanged;
        _sleepVoteReadyCount.OnValueChanged -= HandleSleepVoteCountChanged;
        _sleepVoteRequiredCount.OnValueChanged -= HandleSleepVoteCountChanged;

        if (IsServer)
        {
            NetworkPlayerRegistry.OnPlayerCountChanged -= HandlePlayerCountChanged;
            if (NetworkManager != null)
            {
                NetworkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            }
        }

        _votedClientIds.Clear();
        _isAdvancingSleep = false;
        if (_pendingSleepRoutine != null)
        {
            StopCoroutine(_pendingSleepRoutine);
            _pendingSleepRoutine = null;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer) return;

        TimeManager tm = TimeManager.Instance;
        if (tm == null) return;

        _clockSyncTimer += Time.unscaledDeltaTime;
        if (_clockSyncTimer >= _clockSyncInterval)
        {
            _clockSyncTimer = 0f;
            if (Mathf.Abs(_syncedHour.Value - tm.currentHour) > 0.001f)
            {
                _syncedHour.Value = tm.currentHour;
            }
            if (_syncedTotalDays.Value != tm.totalDaysElapsed)
            {
                _syncedTotalDays.Value = tm.totalDaysElapsed;
            }
        }

        // Auto-pass-out at 02:00 AM (after midnight, before wake-up hour)
        if (NetworkSessionService.CanAdvanceWorldTime && !_isAdvancingSleep && _pendingSleepRoutine == null &&
            tm.currentHour >= _autoPassOutHour && tm.currentHour < tm.wakeUpHour)
        {
            Debug.Log("[TimeManagerNetworkBridge] 02:00 AM reached — triggering server auto-pass-out to next morning.");
            ExecuteServerSleepToMorning();
        }
    }

    /// <summary>
    /// Client/Solo entry point when interacting with a Bed or sleep trigger.
    /// In Play Solo, advances to morning immediately; in Multiplayer, submits a Sleep Vote to the Server.
    /// </summary>
    public void RequestSleepVote()
    {
        if (NetworkSessionService.Instance?.IsSessionReady != true) return;

        if (!IsSpawned)
        {
            Debug.LogWarning("[TimeManagerNetworkBridge] Cannot submit sleep vote: bridge is not spawned.");
            return;
        }

        SubmitSleepVoteServerRpc();
    }

    /// <summary>
    /// Withdraws the local player's sleep vote (the player got out of bed before everyone was ready). BF-12.
    /// </summary>
    public void CancelSleepVote()
    {
        if (!IsSpawned) return;
        CancelSleepVoteServerRpc();
    }

    [ServerRpc(RequireOwnership = false)]
    public void SubmitSleepVoteServerRpc(ServerRpcParams rpcParams = default)
    {
        if (!IsServer || !NetworkSessionService.CanAdvanceWorldTime || _isAdvancingSleep || _pendingSleepRoutine != null) return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (_votedClientIds.Add(senderClientId))
        {
            Debug.Log($"[TimeManagerNetworkBridge] Client {senderClientId} voted to sleep.");
        }

        EvaluateSleepVoteOnServer();
    }

    [ServerRpc(RequireOwnership = false)]
    public void CancelSleepVoteServerRpc(ServerRpcParams rpcParams = default)
    {
        // Too late once everyone is in bed: the fade has already started on every client.
        if (!IsServer || _isAdvancingSleep || _pendingSleepRoutine != null) return;

        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (_votedClientIds.Remove(senderClientId))
        {
            Debug.Log($"[TimeManagerNetworkBridge] Client {senderClientId} got out of bed (vote cancelled).");
        }

        EvaluateSleepVoteOnServer();
    }

    private void HandlePlayerCountChanged(int activePlayerCount)
    {
        if (!IsServer || !IsSpawned) return;
        EvaluateSleepVoteOnServer();
    }

    private void HandleClientDisconnected(ulong clientId)
    {
        if (!IsServer || !IsSpawned) return;
        _votedClientIds.Remove(clientId);
        EvaluateSleepVoteOnServer();
    }

    private void EvaluateSleepVoteOnServer()
    {
        int required = GetActivePlayerCount();
        _sleepVoteRequiredCount.Value = required;
        _sleepVoteReadyCount.Value = _votedClientIds.Count;

        if (NetworkSessionService.CanAdvanceWorldTime && _pendingSleepRoutine == null &&
            _votedClientIds.Count > 0 && _votedClientIds.Count >= required)
        {
            _pendingSleepRoutine = StartCoroutine(SleepAfterFadeOutRoutine());
        }
    }

    // BF-12: every client fades to black first, then the server changes the day (like the house Bed sequence).
    private IEnumerator SleepAfterFadeOutRoutine()
    {
        Debug.Log("[TimeManagerNetworkBridge] All players are in bed — fading out before the next morning.");
        BeginSleepClientRpc();
        yield return new WaitForSecondsRealtime(_sleepFadeOutSeconds);
        _pendingSleepRoutine = null;
        ExecuteServerSleepToMorning();
    }

    [ClientRpc]
    private void BeginSleepClientRpc()
    {
        OnSleepStarted?.Invoke();
    }

    private void ExecuteServerSleepToMorning()
    {
        if (!IsServer || !NetworkSessionService.CanAdvanceWorldTime || _isAdvancingSleep) return;

        _isAdvancingSleep = true;
        try
        {
            TimeManager.GoToSleep();

            _votedClientIds.Clear();
            _sleepVoteRequiredCount.Value = GetActivePlayerCount();
            _sleepVoteReadyCount.Value = 0;

            TimeManager tm = TimeManager.Instance;
            if (tm != null)
            {
                _syncedTotalDays.Value = tm.totalDaysElapsed;
                _syncedHour.Value = tm.currentHour;
            }

            NotifySleepCompletedClientRpc();
        }
        finally
        {
            _isAdvancingSleep = false;
        }
    }

    [ClientRpc]
    private void NotifySleepCompletedClientRpc()
    {
        if (PlayerStamina.Instance != null)
        {
            PlayerStamina.Instance.ResetStamina();
        }

        OnSleepCompleted?.Invoke();
    }

    private void HandleLocalClientConnected(ulong clientId) => ApplyClientTime(invokeNewDayEvent: false);

    private void HandleSyncedHourChanged(float previous, float current) => ApplyClientTime(invokeNewDayEvent: false);

    private void HandleSyncedTotalDaysChanged(int previous, int current) => ApplyClientTime(invokeNewDayEvent: current > previous);

    private void ApplyClientTime(bool invokeNewDayEvent)
    {
        if (IsServer || NetworkSessionService.Instance?.IsSessionReady != true) return;
        TimeManager.Instance?.ApplyNetworkTime(_syncedTotalDays.Value, _syncedHour.Value, invokeNewDayEvent);
    }

    private void HandleSleepVoteCountChanged(int previous, int current)
    {
        OnSleepVoteChanged?.Invoke(_sleepVoteReadyCount.Value, _sleepVoteRequiredCount.Value);
    }

    private int GetActivePlayerCount()
    {
        if (NetworkPlayerRegistry.Instance != null && NetworkPlayerRegistry.Instance.ActivePlayerCount > 0)
        {
            return NetworkPlayerRegistry.Instance.ActivePlayerCount;
        }

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.ConnectedClientsIds.Count > 0)
        {
            return NetworkManager.Singleton.ConnectedClientsIds.Count;
        }

        return 1;
    }
}
