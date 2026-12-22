using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// Root NetworkBehaviour for each player avatar.
/// Handles Owner vs Remote component toggling, facing direction sync, and bridges legacy singleton access.
/// Attach to the Player prefab assigned in NetworkManager.NetworkConfig.PlayerPrefab.
/// </summary>
[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(NetworkTransform))]
public class PlayerNetworkAvatar : NetworkBehaviour
{
    [Header("Component References (Owner-only active)")]
    [Tooltip("PlayerMovement - enabled only for owner (local input authority).")]
    [SerializeField] private PlayerMovement _playerMovement;
    [Tooltip("PlayerStamina - enabled for all, but only owner consumes stamina.")]
    [SerializeField] private PlayerStamina _playerStamina;
    [Tooltip("FarmInputController - enabled only for owner.")]
    [SerializeField] private FarmInputController _farmInputController;
    [Tooltip("HotbarController - enabled only for owner.")]
    [SerializeField] private HotbarController _hotbarController;
    [Tooltip("InteractController - enabled only for owner.")]
    [SerializeField] private InteractController _interactController;
    [Tooltip("ItemCollector - enabled only for owner.")]
    [SerializeField] private ItemCollector _itemCollector;
    [Tooltip("CameraFollow - enabled only for owner.")]
    [SerializeField] private CameraFollow _cameraFollow;
    [Tooltip("AudioListener - enabled only for owner.")]
    [SerializeField] private AudioListener _audioListener;

    [Header("Networking (Sprint 2)")]
    [Tooltip("InventoryNetworkBridge - handles per-player inventory sync.")]
    [SerializeField] private InventoryNetworkBridge _inventoryNetworkBridge;

    [Header("Visuals (Always active)")]
    [Tooltip("SpriteRenderer/Animator for visual representation.")]
    [SerializeField] private SpriteRenderer _spriteRenderer;
    [SerializeField] private Animator _animator;

    [Header("Sync Settings")]
    [Tooltip("How often to sync facing direction (seconds). 0 = every frame.")]
    [SerializeField, Min(0f)] private float facingSyncInterval = 0.05f;

    // NetworkVariables
    private NetworkVariable<FixedString64Bytes> _playerName = new NetworkVariable<FixedString64Bytes>(
        "", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private NetworkVariable<int> _slotIndex = new NetworkVariable<int>(
        -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<Vector2> _facingDirection = new NetworkVariable<Vector2>(
        Vector2.down, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Legacy singleton bridge (for backward compatibility with existing code)
    public static PlayerNetworkAvatar LocalInstance { get; private set; }

    // Cached components
    private NetworkTransform _networkTransform;
    private float _facingSyncTimer;

    public int SlotIndex => _slotIndex.Value;
    public Vector2 FacingDirection => _facingDirection.Value;
    public FixedString64Bytes PlayerName => _playerName.Value;
    public PlayerMovement PlayerMovement => _playerMovement;
    public PlayerStamina PlayerStamina => _playerStamina;
    public FarmInputController FarmInputController => _farmInputController;
    public HotbarController HotbarController => _hotbarController
    ;
    public InteractController InteractController => _interactController;
    public ItemCollector ItemCollector => _itemCollector;
    public CameraFollow CameraFollow => _cameraFollow;
    public SpriteRenderer SpriteRenderer => _spriteRenderer;
    public Animator Animator => _animator;
    public InventoryNetworkBridge InventoryNetworkBridge => _inventoryNetworkBridge;

    public override void OnNetworkSpawn()
    {
        _networkTransform = GetComponent<NetworkTransform>();
        ConfigureNetworkTransform();

        // Initialize InventoryNetworkBridge reference if not set in Inspector
        if (_inventoryNetworkBridge == null)
        {
            _inventoryNetworkBridge = GetComponent<InventoryNetworkBridge>();
        }

        if (_spriteRenderer == null)
        {
            _spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        }
        if (_spriteRenderer != null)
        {
            _spriteRenderer.gameObject.SetActive(true);
            _spriteRenderer.enabled = true;
        }

        if (IsOwner)
        {
            SetupOwnerComponents();
            LocalInstance = this;
            _cameraFollow?.Initialize(transform);
            _playerName.Value = $"Player{_slotIndex.Value + 1}";

            // [MP-HOOK] Apply saved state once local Player_Network avatar and Inventory are ready in Host/Solo mode.
            if (IsServer && SaveManager.Instance != null)
            {
                SaveManager.Instance.LoadGame();
            }
        }
        else
        {
            SetupRemoteComponents();
        }

        // Sync initial facing direction from PlayerMovement if available
        if (IsOwner && _playerMovement != null)
        {
            _facingDirection.Value = _playerMovement.FacingDirection;
        }

        // [MP-HOOK] Ensure Animator starts in Idle on spawn (PlayerMovement drives owner Animator)
        if (_animator != null)
        {
            _animator.SetFloat("Speed", 0f);
        }

        _facingDirection.OnValueChanged += OnFacingDirectionChanged;
    }

    public override void OnNetworkDespawn()
    {
        _facingDirection.OnValueChanged -= OnFacingDirectionChanged;
        UpdateInstancedAreaVisibility(false);
        UpdateMineCollisions(false);

        foreach (Action<bool> callback in _pendingOverflowDropCallbacks.Values)
        {
            callback?.Invoke(false);
        }
        _pendingOverflowDropCallbacks.Clear();
        _overflowDropRequestResults.Clear();

        if (IsOwner && LocalInstance == this)
        {
            LocalInstance = null;
        }
    }

    private void ConfigureNetworkTransform()
    {
        if (_networkTransform == null) return;

        // Owner-authoritative movement for smooth 60 FPS local feel
        // Configured via Inspector on NetworkTransform component
        // Authority = OwnerAuthoritative, Interpolate = true, Position sync only
    }

    private void SetupOwnerComponents()
    {
        // Enable owner-only components
        SetComponentEnabled(_playerMovement, true);
        SetComponentEnabled(_farmInputController, true);
        SetComponentEnabled(_hotbarController, true);
        SetComponentEnabled(_interactController, true);
        SetComponentEnabled(_itemCollector, true);
        SetComponentEnabled(_cameraFollow, true);
        SetComponentEnabled(_audioListener, true);

        // Stamina is enabled for all but only owner consumes
        SetComponentEnabled(_playerStamina, true);

        // NetworkTransform handles position sync
        if (_networkTransform != null) _networkTransform.enabled = true;

        Debug.Log($"[PlayerNetworkAvatar] Owner setup complete for client {OwnerClientId}");
    }

    private void SetupRemoteComponents()
    {
        // Disable input/control components on remote avatars
        SetComponentEnabled(_playerMovement, false);
        SetComponentEnabled(_farmInputController, false);
        SetComponentEnabled(_hotbarController, false);
        SetComponentEnabled(_interactController, false);
        SetComponentEnabled(_itemCollector, false);
        SetComponentEnabled(_cameraFollow, false);
        SetComponentEnabled(_audioListener, false);

        // Stamina enabled for visual sync (UI can read NetworkVariable)
        SetComponentEnabled(_playerStamina, true);

        // NetworkTransform interpolates remote position
        if (_networkTransform != null) _networkTransform.enabled = true;

        Debug.Log($"[PlayerNetworkAvatar] Remote setup for client {OwnerClientId}");
    }

    private void SetComponentEnabled(Behaviour component, bool enabled)
    {
        if (component != null)
        {
            component.enabled = enabled;
        }
    }

    private void Update()
    {
        if (!IsOwner) return;

        // Sync facing direction at interval
        if (facingSyncInterval > 0f)
        {
            _facingSyncTimer += Time.deltaTime;
            if (_facingSyncTimer >= facingSyncInterval)
            {
                _facingSyncTimer = 0f;
                if (_playerMovement != null)
                {
                    _facingDirection.Value = _playerMovement.FacingDirection;
                }
            }
        }
        else
        {
            // Every frame sync
            if (_playerMovement != null)
            {
                _facingDirection.Value = _playerMovement.FacingDirection;
            }
        }

        // [MP-HOOK] Owner Animator (MoveX/MoveY/Speed) is driven directly by PlayerMovement.
        // Calling UpdateAnimator() here overwrote Speed with MoveSpeed (max speed) every frame.
    }

    // [MP-HOOK] Floor presence is independent of the avatar position and local mine layout.
    private readonly NetworkVariable<int> _mineFloor = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    internal void SetMineFloor(int floor)
    {
        if (IsSpawned && IsOwner) _mineFloor.Value = floor;
    }

    private void LateUpdate()
    {
        if (!IsSpawned || IsOwner) return;

        int localFloor = LocalInstance != null ? LocalInstance._mineFloor.Value : 0;
        int remoteFloor = _mineFloor.Value;
        bool inMineRegion = LocalAreaTransition.IsInstancedAreaPosition(transform.position);
        // The position and floor can arrive separately on entry and exit. Show only when both agree.
        UpdateInstancedAreaVisibility(localFloor != remoteFloor || inMineRegion != (remoteFloor > 0));
        UpdateMineCollisions(inMineRegion || remoteFloor > 0);
        UpdateAnimatorFromSyncedDirection(localFloor > 0 && !_isHiddenInInstancedArea);
    }

    private readonly List<Renderer> _hiddenRenderers = new List<Renderer>();
    private readonly List<Collider2D> _disabledColliders = new List<Collider2D>();
    private bool _isHiddenInInstancedArea;
    private bool _mineCollisionsDisabled;
    private Vector2 _previousRemotePosition;

    private void UpdateInstancedAreaVisibility(bool shouldHide)
    {
        if (shouldHide == _isHiddenInInstancedArea) return;
        _isHiddenInInstancedArea = shouldHide;

        if (shouldHide)
        {
            foreach (Renderer avatarRenderer in GetComponentsInChildren<Renderer>())
            {
                if (!avatarRenderer.enabled) continue;
                avatarRenderer.enabled = false;
                _hiddenRenderers.Add(avatarRenderer);
            }
            return;
        }

        foreach (Renderer avatarRenderer in _hiddenRenderers)
            if (avatarRenderer != null) avatarRenderer.enabled = true;
        _hiddenRenderers.Clear();
    }

    // Local rocks can differ between peers. Remote avatars must never affect local mine physics.
    private void UpdateMineCollisions(bool disable)
    {
        if (disable == _mineCollisionsDisabled) return;
        _mineCollisionsDisabled = disable;

        if (disable)
        {
            foreach (Collider2D avatarCollider in GetComponentsInChildren<Collider2D>())
            {
                if (!avatarCollider.enabled) continue;
                avatarCollider.enabled = false;
                _disabledColliders.Add(avatarCollider);
            }
            return;
        }

        foreach (Collider2D avatarCollider in _disabledColliders)
            if (avatarCollider != null) avatarCollider.enabled = true;
        _disabledColliders.Clear();
    }

    private void UpdateAnimator()
    {
        if (_animator == null || _playerMovement == null) return;

        Vector2 faceDir = _playerMovement.FacingDirection;
        _animator.SetFloat("MoveX", faceDir.x);
        _animator.SetFloat("MoveY", faceDir.y);
        _animator.SetFloat("Speed", _playerMovement.MoveSpeed > 0.1f ? 1f : 0f);
    }

    private void UpdateAnimatorFromSyncedDirection(bool visibleInMine)
    {
        if (_animator == null) return;

        Vector2 faceDir = _facingDirection.Value;
        _animator.SetFloat("MoveX", faceDir.x);
        _animator.SetFloat("MoveY", faceDir.y);
        Vector2 position = transform.position;
        float movement = (position - _previousRemotePosition).sqrMagnitude;
        _previousRemotePosition = position;

        // Animate actual interpolated movement. Large entry jumps are teleports.
        _animator.SetFloat("Speed", visibleInMine && movement > 0.000001f && movement < 1f ? 1f : 0f);
    }

    private void OnFacingDirectionChanged(Vector2 previous, Vector2 current)
    {
        // This fires on all clients when owner changes facing
        if (!IsOwner && _animator != null)
        {
            _animator.SetFloat("MoveX", current.x);
            _animator.SetFloat("MoveY", current.y);
        }
    }

    // ==================== SERVER RPCS (Called by Owner) ====================

    /// <summary>
    /// ServerRpc to set the player's display name.
    /// </summary>
    [ServerRpc(RequireOwnership = true)]
    public void SetPlayerNameServerRpc(string name, ServerRpcParams rpcParams = default)
    {
        if (name.Length > 64) name = name.Substring(0, 64);
        _playerName.Value = name;
    }

    /// <summary>
    /// ServerRpc to assign slot index (called by NetworkPlayerRegistry on spawn).
    /// </summary>
    [ServerRpc(RequireOwnership = false)]
    public void AssignSlotServerRpc(int slot, ServerRpcParams rpcParams = default)
    {
        if (slot >= 0 && slot < 4)
        {
            _slotIndex.Value = slot;
        }
    }

    // ==================== CLIENT RPCS (Called by Server) ====================

    /// <summary>
    /// ClientRpc to notify a specific client of their assigned slot.
    /// </summary>
    [ClientRpc]
    public void NotifySlotAssignedClientRpc(int slot, ClientRpcParams clientRpcParams = default)
    {
        if (IsOwner)
        {
            Debug.Log($"[PlayerNetworkAvatar] Slot assigned: {slot}");
        }
    }

    // ==================== PUBLIC API FOR LEGACY CODE BRIDGE ====================

    /// <summary>
    /// Bridge for legacy code that uses PlayerMovement.instance
    /// Returns the LOCAL player's PlayerMovement, or null if not connected.
    /// </summary>
    public static PlayerMovement GetLocalPlayerMovement()
    {
        return LocalInstance?._playerMovement;
    }

    /// <summary>
    /// Bridge for legacy code that uses PlayerStamina.Instance
    /// Returns the LOCAL player's PlayerStamina, or null if not connected.
    /// </summary>
    public static PlayerStamina GetLocalPlayerStamina()
    {
        return LocalInstance?._playerStamina;
    }

    /// <summary>
    /// Bridge for legacy code that uses Inventory.Instance
    /// Returns the LOCAL player's Inventory (via InventoryNetworkBridge - Sprint 2).
    /// </summary>
    public static Inventory GetLocalPlayerInventory()
    {
        if (LocalInstance != null && LocalInstance._inventoryNetworkBridge != null)
        {
            return LocalInstance._inventoryNetworkBridge.LocalInventory;
        }
        return null;
    }

    // [MP-HOOK] Server-managed overflow drop spawning when a client's inventory is full (fishing / ranch).
    private int _nextOverflowDropRequestId = 1;
    private readonly Dictionary<int, Action<bool>> _pendingOverflowDropCallbacks = new Dictionary<int, Action<bool>>();
    private readonly Dictionary<int, bool> _overflowDropRequestResults = new Dictionary<int, bool>();

    internal bool RequestSpawnOverflowDrop(
        ItemData item,
        int amount,
        Vector3 origin,
        CropQuality quality,
        Action<bool> onCompleted = null,
        int transactionId = 0,
        byte transactionKind = 0)
    {
        if (!IsSpawned || !IsOwner || item == null || string.IsNullOrEmpty(item.ItemID) || amount <= 0)
        {
            onCompleted?.Invoke(false);
            return false;
        }

        if (NetworkManager == null || NetworkManager.ShutdownInProgress)
        {
            onCompleted?.Invoke(false);
            return false;
        }

        int requestId = _nextOverflowDropRequestId++;
        FixedString64Bytes itemId = new FixedString64Bytes(item.ItemID);
        Vector2 requestedOrigin = new Vector2(origin.x, origin.y);
        byte qualityByte = (byte)quality;
        if (onCompleted != null)
        {
            _pendingOverflowDropCallbacks[requestId] = onCompleted;
            StartCoroutine(RetryOverflowDropRpc(
                requestId,
                itemId,
                amount,
                requestedOrigin,
                qualityByte,
                transactionId,
                transactionKind));
        }

        RequestSpawnOverflowDropServerRpc(
            requestId,
            itemId,
            amount,
            requestedOrigin,
            qualityByte,
            transactionId,
            transactionKind);
        return true;
    }

    private IEnumerator RetryOverflowDropRpc(
        int requestId,
        FixedString64Bytes itemId,
        int amount,
        Vector2 requestedOrigin,
        byte qualityByte,
        int transactionId,
        byte transactionKind)
    {
        while (_pendingOverflowDropCallbacks.ContainsKey(requestId))
        {
            yield return new WaitForSecondsRealtime(1f);
            if (!_pendingOverflowDropCallbacks.ContainsKey(requestId)) yield break;
            RequestSpawnOverflowDropServerRpc(
                requestId,
                itemId,
                amount,
                requestedOrigin,
                qualityByte,
                transactionId,
                transactionKind);
        }
    }

    [ServerRpc(RequireOwnership = true)]
    private void RequestSpawnOverflowDropServerRpc(
        int requestId,
        FixedString64Bytes itemId,
        int amount,
        Vector2 requestedOrigin,
        byte qualityByte,
        int transactionId,
        byte transactionKind,
        ServerRpcParams rpcParams = default)
    {
        ulong senderClientId = rpcParams.Receive.SenderClientId;
        if (senderClientId != OwnerClientId) return;

        bool success;
        if (_overflowDropRequestResults.TryGetValue(requestId, out success))
        {
            // Reuse the server result so a lost acknowledgement cannot spawn a duplicate.
        }
        else
        {
            success = false;
            bool canSpawnRanchTakeOut = transactionKind != 1 ||
                                        RanchManager.CanCompleteTakeOut(transactionId);
            if (canSpawnRanchTakeOut && !itemId.IsEmpty && amount > 0 && amount <= 99)
            {
                ItemData item = ItemDatabase.Instance != null ? ItemDatabase.Instance.GetItemById(itemId.ToString()) : null;
                ItemDropSpawner spawner = ItemDropSpawner.Instance != null
                    ? ItemDropSpawner.Instance
                    : FindFirstObjectByType<ItemDropSpawner>();
                if (item != null && spawner != null)
                {
                    Vector3 spawnOrigin = ((Vector2)transform.position - requestedOrigin).sqrMagnitude <= 16f
                        ? new Vector3(requestedOrigin.x, requestedOrigin.y, 0f)
                        : new Vector3(transform.position.x, transform.position.y, 0f);
                    CropQuality quality = Enum.IsDefined(typeof(CropQuality), (int)qualityByte)
                        ? (CropQuality)qualityByte
                        : CropQuality.Normal;

                    WorldItem drop = spawner.SpawnDrop(item, amount, spawnOrigin, quality);
                    success = drop != null && drop.TryGetComponent<NetworkObject>(out var netObj) && netObj.IsSpawned;
                }
            }
            _overflowDropRequestResults[requestId] = success;
        }

        if (success && transactionKind == 1)
        {
            RanchManager.NotifyOverflowDropSpawned(transactionId);
        }

        ClientRpcParams targetRpcParams = new ClientRpcParams
        {
            Send = new ClientRpcSendParams
            {
                TargetClientIds = new[] { senderClientId }
            }
        };
        NotifyOverflowDropResultClientRpc(requestId, success, targetRpcParams);
    }

    [ClientRpc]
    private void NotifyOverflowDropResultClientRpc(int requestId, bool success, ClientRpcParams clientRpcParams = default)
    {
        if (!IsOwner) return;
        if (_pendingOverflowDropCallbacks.Remove(requestId, out Action<bool> callback))
        {
            callback?.Invoke(success);
        }
    }

    // [SFX-HOOK] Transient positional world SFX broadcast (owner-excluded, server-validated & rate-limited).
    private float _nextAllowedWorldSfxServerTime;
    private const float WorldSfxServerMinInterval = 0.04f;
    private const float WorldSfxMaxOriginDistance = 25f;

    public void BroadcastWorldSfx(SFXId id, Vector3 worldPos)
    {
        // Each mine floor owns its tool and combat sounds.
        if (!IsOwner || !IsSpawned || id == SFXId.None || _mineFloor.Value > 0) return;
        if (SFXManager.Instance != null && !SFXManager.Instance.IsNetworkWorldAllowed(id)) return;
        PlayWorldSfxServerRpc((byte)id, new Vector2(worldPos.x, worldPos.y));
    }

    [ServerRpc]
    private void PlayWorldSfxServerRpc(byte sfxIdByte, Vector2 worldPos)
    {
        if (!Enum.IsDefined(typeof(SFXId), sfxIdByte)) return;
        SFXId sfxId = (SFXId)sfxIdByte;
        if (sfxId == SFXId.None) return;
        if (SFXManager.Instance != null && !SFXManager.Instance.IsNetworkWorldAllowed(sfxId)) return;

        float now = Time.unscaledTime;
        if (now < _nextAllowedWorldSfxServerTime) return;
        _nextAllowedWorldSfxServerTime = now + WorldSfxServerMinInterval;

        if (Vector2.Distance(worldPos, transform.position) > WorldSfxMaxOriginDistance)
        {
            worldPos = transform.position;
        }

        PlayWorldSfxClientRpc(sfxIdByte, worldPos);
    }

    [ClientRpc]
    private void PlayWorldSfxClientRpc(byte sfxIdByte, Vector2 worldPos)
    {
        if (IsOwner) return;
        if (SFXManager.Instance == null) return;
        if (LocalInstance != null && LocalInstance.gameObject.scene != gameObject.scene) return;
        SFXManager.Instance.PlayWorld((SFXId)sfxIdByte, new Vector3(worldPos.x, worldPos.y, 0f));
    }
}