using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Centralized, pooled SFX service supporting local 2D playback, 2D-safe positional world playback,
/// controlled looping, concurrency caps, cooldowns, and centralized UI button click feedback.
/// </summary>
public class SFXManager : MonoBehaviour
{
    public static SFXManager Instance { get; private set; }

    [Header("Database & Routing")]
    [SerializeField] private SFXDatabase database;
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Header("Background Music")]
    [Tooltip("Optional dedicated AudioSource on this GameObject. Leave empty to add one when gameplay starts.")]
    [SerializeField] private AudioSource backgroundMusicSource;

    [Header("Master & Pool Settings")]
    [Range(0f, 1f)]
    [SerializeField] private float masterSfxVolume = 1f;

    [Tooltip("Maximum pooled one-shot AudioSource voices.")]
    [Range(16, 48)]
    [SerializeField] private int maxPoolVoices = 28;

    [Tooltip("Maximum simultaneous footstep voices across all players.")]
    [Range(1, 12)]
    [SerializeField] private int maxFootstepVoices = 6;

    [Tooltip("Maximum simultaneous resource hit/gather voices.")]
    [Range(1, 10)]
    [SerializeField] private int maxResourceGatherVoices = 5;

    [Tooltip("Maximum simultaneous resource destruction voices (e.g. 15x15 AOE).")]
    [Range(1, 10)]
    [SerializeField] private int maxResourceDestroyVoices = 4;

    [Header("2D Spatial Settings")]
    [Tooltip("Spatial blend used for positional world SFX (0 = 2D, 1 = 3D pan+attenuation).")]
    [Range(0f, 1f)]
    [SerializeField] private float worldSpatialBlend = 0.85f;

    [Tooltip("Distance within which positional world SFX plays at full volume.")]
    [Min(0.5f)]
    [SerializeField] private float worldMinDistance = 3.0f;

    [Header("Centralized UI Click")]
    [Tooltip("Automatically play sfx_ui_click when any interactable UnityEngine.UI.Button is clicked.")]
    [SerializeField] private bool enableGlobalUiButtonClicks = true;

    [Header("Diagnostics (Dev Only)")]
    [Tooltip("Disabled by default. Logs SFX playback requests, clip loadState, and dspTime in Editor/Dev builds.")]
    [SerializeField] private bool enableTimingDiagnostics = false;

    private struct VoiceSlot
    {
        public AudioSource source;
        public SFXId sfxId;
        public SFXCategory category;
        public int priority;
        public float startTime;
        public float endTime;
    }

    private sealed class LoopEntry
    {
        public SFXId sfxId;
        public object ownerKey;
        public AudioSource source;
    }

    private struct CooldownKey : System.IEquatable<CooldownKey>
    {
        public SFXId id;
        public int emitterKey;

        public bool Equals(CooldownKey other) => id == other.id && emitterKey == other.emitterKey;
        public override bool Equals(object obj) => obj is CooldownKey other && Equals(other);
        public override int GetHashCode() => ((int)id * 397) ^ emitterKey;
    }

    private BackgroundMusicSettings _backgroundMusicSettings;
    private VoiceSlot[] _pool;
    private readonly Dictionary<CooldownKey, float> _lastPlayedTime = new Dictionary<CooldownKey, float>();
    private readonly List<LoopEntry> _activeLoops = new List<LoopEntry>();
    private readonly List<RaycastResult> _uiRaycastResults = new List<RaycastResult>(16);
    private PointerEventData _pointerEventData;
    private Button _pressedButton;
    private AudioListener _cachedListener;
    private float _nextListenerRefreshTime;
    private Transform _poolRoot;

    public float MasterSfxVolume
    {
        get => masterSfxVolume;
        set => masterSfxVolume = Mathf.Clamp01(value);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureInstanceExists()
    {
        if (Instance != null) return;

        SFXManager existing = FindAnyObjectByType<SFXManager>();
        if (existing != null) return;

        GameObject go = new GameObject("SFXManager");
        go.AddComponent<SFXManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (database == null)
        {
            database = Resources.Load<SFXDatabase>(SFXDatabase.DefaultResourcesPath);
        }

        if (database != null)
        {
            database.RebuildLookup();
            PreloadDatabaseClips();
        }

        InitializePool();
        SceneManager.sceneLoaded += HandleSceneLoaded;
        NetworkSessionService.OnLocalClientDisconnected += HandleNetworkDisconnected;

        _backgroundMusicSettings = Resources.Load<BackgroundMusicSettings>(BackgroundMusicSettings.DefaultResourcesPath);
        if (backgroundMusicSource != null && backgroundMusicSource.gameObject != gameObject)
        {
            backgroundMusicSource = null;
        }
        if (backgroundMusicSource != null) backgroundMusicSource.playOnAwake = false;
        StopBackgroundMusic();

        NetworkSessionService.OnSessionModeChanged += HandleMusicSessionModeChanged;
        HandleMusicSessionModeChanged(NetworkSessionService.Instance?.CurrentMode ?? NetworkSessionService.SessionMode.Offline);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        NetworkSessionService.OnLocalClientDisconnected -= HandleNetworkDisconnected;
        NetworkSessionService.OnSessionModeChanged -= HandleMusicSessionModeChanged;
        StopAllLoops();

        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void HandleNetworkDisconnected(ulong clientId)
    {
        StopAllLoops();
    }

    private void HandleMusicSessionModeChanged(NetworkSessionService.SessionMode mode)
    {
        NetworkSessionService session = NetworkSessionService.Instance;
        if (mode == NetworkSessionService.SessionMode.Offline || session == null || !session.IsSessionReady)
        {
            StopBackgroundMusic();
            return;
        }

        // The assigned clip also guards playback while Unity is loading or audio is paused.
        if (backgroundMusicSource != null && backgroundMusicSource.clip != null) return;

        AudioClip clip = _backgroundMusicSettings != null ? _backgroundMusicSettings.Clip : null;
        if (clip == null || clip.samples == 0 || clip.loadState == AudioDataLoadState.Failed) return;

        if (backgroundMusicSource == null) backgroundMusicSource = gameObject.AddComponent<AudioSource>();
        backgroundMusicSource.playOnAwake = false;
        backgroundMusicSource.spatialBlend = 0f;
        backgroundMusicSource.outputAudioMixerGroup = null;
        backgroundMusicSource.volume = _backgroundMusicSettings.Volume;
        backgroundMusicSource.loop = _backgroundMusicSettings.Loop;
        backgroundMusicSource.clip = clip;
        backgroundMusicSource.Play();
    }

    private void StopBackgroundMusic()
    {
        if (backgroundMusicSource == null || backgroundMusicSource.clip == null) return;

        backgroundMusicSource.Stop();
        backgroundMusicSource.clip = null;
    }

    private void PreloadDatabaseClips()
    {
        if (database == null) return;
        IReadOnlyList<SFXDefinition> entries = database.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            AudioClip clip = entries[i]?.clip;
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }
    }

    private void OnApplicationQuit()
    {
        StopAllLoops();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StopAllLoops();
        _cachedListener = null;
        _pressedButton = null;
    }

    private void InitializePool()
    {
        if (_poolRoot == null)
        {
            GameObject root = new GameObject("SFX_VoicePool");
            root.transform.SetParent(transform, false);
            _poolRoot = root.transform;
        }

        _pool = new VoiceSlot[maxPoolVoices];
        for (int i = 0; i < maxPoolVoices; i++)
        {
            GameObject voiceGo = new GameObject($"Voice_{i:00}");
            voiceGo.transform.SetParent(_poolRoot, false);
            AudioSource src = voiceGo.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.outputAudioMixerGroup = sfxMixerGroup;

            _pool[i] = new VoiceSlot
            {
                source = src,
                sfxId = SFXId.None,
                category = SFXCategory.UI,
                priority = 0,
                startTime = 0f,
                endTime = 0f
            };
        }
    }

    private void Update()
    {
        if (enableGlobalUiButtonClicks)
        {
            PollGlobalUiButtonClicks();
        }
    }

    // ==================== PUBLIC PLAYBACK API ====================

    /// <summary>
    /// Returns true if the SFXDatabase is loaded and has a valid AudioClip for this SFXId.
    /// Used by legacy audio components to decide whether to fall back to their local clips.
    /// </summary>
    public bool HasClip(SFXId id)
    {
        return TryGetPlayableDefinition(id, out _);
    }

    /// <summary>
    /// Returns true if this SFXId is permitted to be broadcast as a positional world sound over the network.
    /// </summary>
    public bool IsNetworkWorldAllowed(SFXId id)
    {
        if (!TryGetPlayableDefinition(id, out SFXDefinition def)) return false;
        return def.category switch
        {
            SFXCategory.FarmingTool => true,
            SFXCategory.ResourceGather => true,
            SFXCategory.ResourceDestroy => true,
            SFXCategory.Structure => true,
            SFXCategory.Combat => id == SFXId.SwordSwing || id == SFXId.EnemyHit || id == SFXId.EnemyDie,
            SFXCategory.Fishing => id == SFXId.Cast,
            SFXCategory.Economy => id == SFXId.BinDeposit,
            SFXCategory.Ranch => id == SFXId.AnimalEat || id == SFXId.AnimalHarvest || id == SFXId.AnimalPet || id == SFXId.FeedTrough,
            _ => false
        };
    }

    public void PlayLocal(SFXId id, float volumeScale = 1f)
    {
        PlayInternal(id, Vector3.zero, isPositional: false, volumeScale, emitterKey: 0);
    }

    public void PlayWorld(SFXId id, Vector3 worldPos, float volumeScale = 1f)
    {
        int emitterKey = ComputeSpatialEmitterKey(worldPos);
        PlayInternal(id, worldPos, isPositional: true, volumeScale, emitterKey);
    }

    /// <summary>
    /// Strategy B: Plays locally for the initiating player immediately and broadcasts
    /// to remote clients via PlayerNetworkAvatar (excluding the sender to prevent double playback).
    /// </summary>
    public void PlayWorldNetworked(SFXId id, Vector3 worldPos, float volumeScale = 1f)
    {
        PlayWorld(id, worldPos, volumeScale);

        if (NetworkManager.Singleton != null &&
            NetworkManager.Singleton.IsListening &&
            PlayerNetworkAvatar.LocalInstance != null &&
            PlayerNetworkAvatar.LocalInstance.IsSpawned)
        {
            PlayerNetworkAvatar.LocalInstance.BroadcastWorldSfx(id, worldPos);
        }
    }

    public void PlayError()
    {
        PlayLocal(SFXId.UiError);
    }

    public void StartLoop(SFXId id, object ownerKey, float volumeScale = 1f)
    {
        if (id == SFXId.None || ownerKey == null) return;
        if (!TryGetPlayableDefinition(id, out SFXDefinition def)) return;

        // Avoid restarting if this owner already has an active loop for this SFXId
        for (int i = 0; i < _activeLoops.Count; i++)
        {
            LoopEntry existing = _activeLoops[i];
            if (existing.sfxId == id && ReferenceEquals(existing.ownerKey, ownerKey))
            {
                if (existing.source != null && !existing.source.isPlaying)
                {
                    existing.source.Play();
                }
                return;
            }
        }

        GameObject loopGo = new GameObject($"Loop_{id}");
        loopGo.transform.SetParent(_poolRoot, false);
        AudioSource src = loopGo.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.loop = true;
        src.clip = def.clip;
        src.volume = Mathf.Clamp01(def.baseVolume * masterSfxVolume * volumeScale);
        src.pitch = 1f;
        src.spatialBlend = 0f;
        src.outputAudioMixerGroup = sfxMixerGroup;
        src.Play();

        _activeLoops.Add(new LoopEntry
        {
            sfxId = id,
            ownerKey = ownerKey,
            source = src
        });
    }

    public void StopLoop(SFXId id, object ownerKey)
    {
        if (ownerKey == null) return;

        for (int i = _activeLoops.Count - 1; i >= 0; i--)
        {
            LoopEntry entry = _activeLoops[i];
            if (entry.sfxId == id && ReferenceEquals(entry.ownerKey, ownerKey))
            {
                if (entry.source != null)
                {
                    entry.source.Stop();
                    Destroy(entry.source.gameObject);
                }
                _activeLoops.RemoveAt(i);
            }
        }
    }

    public void StopAllLoopsForOwner(object ownerKey)
    {
        if (ownerKey == null) return;

        for (int i = _activeLoops.Count - 1; i >= 0; i--)
        {
            LoopEntry entry = _activeLoops[i];
            if (ReferenceEquals(entry.ownerKey, ownerKey))
            {
                if (entry.source != null)
                {
                    entry.source.Stop();
                    Destroy(entry.source.gameObject);
                }
                _activeLoops.RemoveAt(i);
            }
        }
    }

    public void StopAllLoops()
    {
        for (int i = _activeLoops.Count - 1; i >= 0; i--)
        {
            LoopEntry entry = _activeLoops[i];
            if (entry.source != null)
            {
                entry.source.Stop();
                Destroy(entry.source.gameObject);
            }
        }
        _activeLoops.Clear();
    }

    // ==================== CORE VOICE SELECTION & CONCURRENCY ====================

    private static int ComputeSpatialEmitterKey(Vector3 worldPos)
    {
        // Quantize to ~1.5-unit cells so distinct players/emitters do not suppress each other's cooldowns
        int qx = Mathf.RoundToInt(worldPos.x / 1.5f);
        int qy = Mathf.RoundToInt(worldPos.y / 1.5f);
        return (qx * 73856093) ^ (qy * 19349663);
    }

    private void PlayInternal(SFXId id, Vector3 worldPos, bool isPositional, float volumeScale, int emitterKey)
    {
        if (id == SFXId.None || _pool == null || _pool.Length == 0) return;
        if (!TryGetPlayableDefinition(id, out SFXDefinition def)) return;

        float now = Time.unscaledTime;

        // 1. Per-(SFXId, emitter) cooldown check
        CooldownKey cooldownKey = new CooldownKey { id = id, emitterKey = emitterKey };
        if (def.cooldown > 0f && _lastPlayedTime.TryGetValue(cooldownKey, out float lastTime))
        {
            if (now - lastTime < def.cooldown) return;
        }

        // 2. Per-SFXId & per-category concurrency check
        int sameIdCount = 0;
        int categoryCount = 0;
        int categoryCap = GetCategoryVoiceCap(def.category);

        for (int i = 0; i < _pool.Length; i++)
        {
            if (!_pool[i].source.isPlaying && now >= _pool[i].endTime) continue;
            if (_pool[i].sfxId == id) sameIdCount++;
            if (_pool[i].category == def.category) categoryCount++;
        }

        if (def.maxSimultaneousVoices > 0 && sameIdCount >= def.maxSimultaneousVoices)
        {
            return;
        }

        if (categoryCap > 0 && categoryCount >= categoryCap)
        {
            return;
        }

        // 3. Find free or lowest-priority voice
        int slotIndex = AcquireVoiceSlot(def.priority, now);
        if (slotIndex < 0) return;

        float pitch = UnityEngine.Random.Range(
            Mathf.Min(def.pitchRange.x, def.pitchRange.y),
            Mathf.Max(def.pitchRange.x, def.pitchRange.y));

        float volVar = UnityEngine.Random.Range(
            Mathf.Min(def.volumeVariationRange.x, def.volumeVariationRange.y),
            Mathf.Max(def.volumeVariationRange.x, def.volumeVariationRange.y));

        float finalVolume = Mathf.Clamp01(def.baseVolume * volVar * masterSfxVolume * volumeScale);
        if (finalVolume <= 0.001f) return;

        AudioSource src = _pool[slotIndex].source;
        src.Stop();
        src.clip = def.clip;
        src.volume = finalVolume;
        src.pitch = Mathf.Clamp(pitch, 0.5f, 2f);
        // Unity AudioSource.priority uses 0 = highest, 255 = lowest; invert our custom priority (0..255).
        src.priority = Mathf.Clamp(255 - def.priority, 0, 255);
        src.loop = false;
        src.outputAudioMixerGroup = sfxMixerGroup;

        if (isPositional && def.isSpatial)
        {
            src.spatialBlend = worldSpatialBlend;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = worldMinDistance;
            src.maxDistance = Mathf.Max(worldMinDistance + 1f, def.maxDistance);
            src.transform.position = new Vector3(worldPos.x, worldPos.y, GetListenerZ());
        }
        else
        {
            src.spatialBlend = 0f;
            src.transform.localPosition = Vector3.zero;
        }

        src.Play();

        float clipDuration = def.clip.length / Mathf.Max(0.1f, src.pitch);
        _pool[slotIndex].sfxId = id;
        _pool[slotIndex].category = def.category;
        _pool[slotIndex].priority = def.priority;
        _pool[slotIndex].startTime = now;
        _pool[slotIndex].endTime = now + clipDuration;

        _lastPlayedTime[cooldownKey] = now;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (enableTimingDiagnostics)
        {
            Debug.Log($"[SFX-DIAG] id={id} reqT={Time.unscaledTimeAsDouble:F4} dspT={AudioSettings.dspTime:F4} load={def.clip.loadState} vol={finalVolume:F3} pitch={src.pitch:F3} spatial={(isPositional && def.isSpatial)}");
        }
#endif
    }

    private int AcquireVoiceSlot(int incomingPriority, float now)
    {
        int bestStealIndex = -1;
        int lowestPriority = incomingPriority;
        float oldestStartTime = float.MaxValue;

        for (int i = 0; i < _pool.Length; i++)
        {
            AudioSource src = _pool[i].source;
            if (!src.isPlaying || now >= _pool[i].endTime)
            {
                return i;
            }

            if (_pool[i].priority < lowestPriority ||
                (_pool[i].priority == lowestPriority && _pool[i].startTime < oldestStartTime))
            {
                lowestPriority = _pool[i].priority;
                oldestStartTime = _pool[i].startTime;
                bestStealIndex = i;
            }
        }

        return bestStealIndex;
    }

    private int GetCategoryVoiceCap(SFXCategory category)
    {
        return category switch
        {
            SFXCategory.Footstep => maxFootstepVoices,
            SFXCategory.ResourceGather => maxResourceGatherVoices,
            SFXCategory.ResourceDestroy => maxResourceDestroyVoices,
            _ => 0
        };
    }

    private bool TryGetPlayableDefinition(SFXId id, out SFXDefinition def)
    {
        def = null;
        if (database == null)
        {
            database = Resources.Load<SFXDatabase>(SFXDatabase.DefaultResourcesPath);
        }
        if (database == null) return false;
        if (!database.TryGetDefinition(id, out def) || def == null || def.clip == null) return false;
        return true;
    }

    private float GetListenerZ()
    {
        float now = Time.unscaledTime;
        if ((_cachedListener == null || !_cachedListener.isActiveAndEnabled) && now >= _nextListenerRefreshTime)
        {
            _cachedListener = FindAnyObjectByType<AudioListener>();
            _nextListenerRefreshTime = now + 1f;
        }
        return _cachedListener != null ? _cachedListener.transform.position.z : 0f;
    }

    // ==================== CENTRALIZED UI BUTTON CLICK WATCHER ====================

    private void PollGlobalUiButtonClicks()
    {
        EventSystem es = EventSystem.current;
        if (es == null) return;

        if (Input.GetMouseButtonDown(0))
        {
            _pressedButton = RaycastTopButton(es);
        }
        else if (Input.GetMouseButtonUp(0))
        {
            if (_pressedButton != null)
            {
                Button releasedButton = RaycastTopButton(es);
                if (releasedButton == _pressedButton &&
                    releasedButton.isActiveAndEnabled &&
                    releasedButton.IsInteractable())
                {
                    PlayLocal(SFXId.UiClick);
                }
                _pressedButton = null;
            }
        }
        else if (Input.GetButtonDown("Submit") && es.currentSelectedGameObject != null)
        {
            Button selectedBtn = es.currentSelectedGameObject.GetComponent<Button>();
            if (selectedBtn != null && selectedBtn.isActiveAndEnabled && selectedBtn.IsInteractable())
            {
                PlayLocal(SFXId.UiClick);
            }
        }
    }

    private Button RaycastTopButton(EventSystem es)
    {
        if (_pointerEventData == null)
        {
            _pointerEventData = new PointerEventData(es);
        }
        else
        {
            _pointerEventData.Reset();
        }

        _pointerEventData.position = Input.mousePosition;
        _uiRaycastResults.Clear();
        es.RaycastAll(_pointerEventData, _uiRaycastResults);

        if (_uiRaycastResults.Count == 0) return null;

        GameObject topHit = _uiRaycastResults[0].gameObject;
        if (topHit == null) return null;

        Button btn = topHit.GetComponentInParent<Button>();
        if (btn != null && btn.isActiveAndEnabled && btn.IsInteractable())
        {
            return btn;
        }
        return null;
    }
}
