using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// BF-13 (S5-T1 scope): per-player areas for co-op sessions.
/// A co-op session cannot use a single-mode scene load for houses, stores or the mine, because NGO would move
/// every connected player into that scene. Instead each machine loads the area scene for its own player only,
/// additively and shifted far away from the farm (<see cref="AreaSpacing"/> per build index along X).
/// Main.unity stays loaded and active, so the networked avatars, bridges and farm state keep running.
/// While the local player is inside an area this class swaps the farm camera / global lights for the area ones,
/// hides duplicate area HUD copies and the farm minimap, and teleports the avatar back to the recorded farm position on exit.
/// Houses and stores share one layout per scene (players in the same house see each other);
/// the mine is built per machine, so remote avatars inside the mine region are hidden (see <see cref="IsInstancedAreaPosition"/>).
/// Play Solo reuses this path for the house and uses BF-7 single-mode loads for other destinations.
/// </summary>
public static class LocalAreaTransition
{
    /// <summary>Distance along X between two area regions; area build index N is centered at N * AreaSpacing.</summary>
    public const float AreaSpacing = 2000f;

    // Half the width of one area region; the farm (build index 0) must stay inside |x| < AreaSpacing / 2.
    private const float AreaHalfExtent = AreaSpacing * 0.5f;

    // Areas whose content is generated per machine (not shared between players).
    private static readonly string[] InstancedAreaSceneNames = { "Mine" };

    private static string _areaSceneName;
    private static string _cancelledAreaSceneName;
    private static Scene _areaScene;
    private static bool _isLoading;
    private static bool _isUnloading;
    private static Vector3 _farmReturnPosition;
    private static Camera _farmCamera;
    private static ScreenFader _farmScreenFader;
    private static readonly List<GameObject> _hiddenObjects = new List<GameObject>();
    private static readonly HashSet<int> _instancedBuildIndices = new HashSet<int>();
    private static bool _instancedIndicesResolved;

    /// <summary>True while the local player is inside (or entering) a local area scene.</summary>
    public static bool IsInArea => !string.IsNullOrEmpty(_areaSceneName);

    internal static bool IsInSoloHouse => _areaSceneName == NetworkSceneTransition.HouseScene &&
                                          NetworkSessionService.Instance?.IsSolo == true;

    /// <summary>True while an area scene is loading or unloading.</summary>
    public static bool IsBusy => _isLoading || _isUnloading;

    /// <summary>Farm position the local player returns to when leaving the current area.</summary>
    public static Vector3 FarmReturnPosition => _farmReturnPosition;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        ClearState();
        _instancedBuildIndices.Clear();
        _instancedIndicesResolved = false;
        _cancelledAreaSceneName = null;
        NetworkSessionService.OnLocalClientDisconnected -= HandleLocalClientDisconnected;
        NetworkSessionService.OnSessionModeChanged -= HandleSessionModeChanged;
        SceneManager.sceneLoaded -= UnloadCancelledArea;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded -= HandleAnySceneLoaded;
        SceneManager.sceneLoaded += HandleAnySceneLoaded;
    }

    /// <summary>
    /// True when scene changes of this session must use local areas: any client, or a non-Solo host.
    /// Once inside an area the exit always uses the same mode as the entry.
    /// </summary>
    public static bool ShouldUseLocalAreas()
    {
        if (IsInArea) return true;

        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening) return false;
        if (!networkManager.IsServer) return true;

        NetworkSessionService session = NetworkSessionService.Instance;
        if (session != null) return !session.IsSolo;
        return networkManager.ConnectedClientsIds.Count > 1;
    }

    /// <summary>True when <paramref name="sceneName"/> is the farm scene that stays loaded (the active scene).</summary>
    public static bool IsFarmScene(string sceneName)
    {
        return !string.IsNullOrEmpty(sceneName) && SceneManager.GetActiveScene().name == sceneName;
    }

    /// <summary>
    /// Loads <paramref name="sceneName"/> additively for the local player only. Returns true when the load has started.
    /// </summary>
    public static bool EnterArea(string sceneName, Vector3 farmReturnPosition)
    {
        if (IsInArea || IsBusy)
        {
            Debug.LogWarning($"[LocalAreaTransition] Cannot enter '{sceneName}': another area ('{_areaSceneName}') is active or still loading.");
            return false;
        }

        int buildIndex = GetBuildIndex(sceneName);
        if (buildIndex <= 0)
        {
            Debug.LogWarning($"[LocalAreaTransition] Scene '{sceneName}' is not in Build Settings (or is the farm scene); cannot load it as an area.");
            return false;
        }

        HookSessionEvents();
        RegisterSceneSyncFilter();

        _areaSceneName = sceneName;
        _farmReturnPosition = farmReturnPosition;
        _farmCamera = Camera.main;
        _farmScreenFader = ScreenFader.Instance;
        _isLoading = true;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
        if (operation == null)
        {
            Debug.LogWarning($"[LocalAreaTransition] LoadSceneAsync('{sceneName}') failed to start.");
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            ClearState();
            return false;
        }

        // Main.unity (and MapNavigator) stays loaded in co-op: a running auto-move / guide would keep steering toward a farm target.
        if (MapNavigator.Instance != null) MapNavigator.Instance.Stop();

        // Stop the player at the door while the area streams in; released in HandleSceneLoaded.
        if (PlayerMovement.instance != null) PlayerMovement.instance.SetMovementLocked(true);
        Debug.Log($"[LocalAreaTransition] Entering local area '{sceneName}' (return to {farmReturnPosition}).");
        return true;
    }

    /// <summary>
    /// Teleports the local player back to <see cref="FarmReturnPosition"/>, restores the farm camera / lights
    /// and unloads the area scene. Returns true when the exit has started.
    /// </summary>
    public static bool ExitToFarm()
    {
        if (!IsInArea || _isLoading)
        {
            Debug.LogWarning("[LocalAreaTransition] ExitToFarm ignored: no loaded local area.");
            return false;
        }

        TeleportLocalPlayer(_farmReturnPosition);
        PlayerNetworkAvatar.LocalInstance?.SetMineFloor(0);
        RestoreFarm();

        Scene areaScene = _areaScene;
        string areaName = _areaSceneName;
        if (IsInSoloHouse) AreaSwitch.currentScene = null;
        ClearState();

        if (areaScene.IsValid() && areaScene.isLoaded)
        {
            // Stop area cameras, scripts and colliders this frame; the unload finishes asynchronously.
            foreach (GameObject root in areaScene.GetRootGameObjects())
            {
                root.SetActive(false);
            }

            AsyncOperation operation = SceneManager.UnloadSceneAsync(areaScene);
            if (operation != null)
            {
                _isUnloading = true;
                operation.completed += _ => _isUnloading = false;
            }
        }

        Debug.Log($"[LocalAreaTransition] Left local area '{areaName}' (back at {_farmReturnPosition}).");
        return true;
    }

    /// <summary>World offset applied to <paramref name="scene"/> (zero for the farm or when the scene is not a local area).</summary>
    public static Vector3 GetAreaOffset(Scene scene)
    {
        if (!IsInArea || !scene.IsValid() || scene != _areaScene) return Vector3.zero;
        return GetOffsetForBuildIndex(scene.buildIndex);
    }

    /// <summary>True when <paramref name="target"/> belongs to the local area scene loaded on this machine.</summary>
    public static bool IsLocalAreaObject(GameObject target)
    {
        return target != null && IsInArea && _areaScene.IsValid() && target.scene == _areaScene;
    }

    /// <summary>Returns the loaded local area scene that contains <paramref name="worldPosition"/>, or an invalid scene.</summary>
    public static Scene GetLocalAreaSceneAt(Vector3 worldPosition)
    {
        if (!IsInArea || _isLoading || !_areaScene.IsValid() || !_areaScene.isLoaded) return default;
        return IsInsideRegion(worldPosition, _areaScene.buildIndex) ? _areaScene : default;
    }

    /// <summary>True when <paramref name="worldPosition"/> lies in the region of a per-machine area (the mine).</summary>
    public static bool IsInstancedAreaPosition(Vector3 worldPosition)
    {
        if (Mathf.Abs(worldPosition.x) < AreaHalfExtent) return false;

        ResolveInstancedBuildIndices();
        int index = Mathf.RoundToInt(worldPosition.x / AreaSpacing);
        return _instancedBuildIndices.Contains(index);
    }

    // [MP-HOOK] Only the owner moves to the authored entry; floor identity is separate from position.
    internal static void EnterMineFloor(int floor, Vector3 entryPosition)
    {
        TeleportLocalPlayer(entryPosition);
        PlayerNetworkAvatar.LocalInstance?.SetMineFloor(floor);
    }

    /// <summary>Position to store in the save file: the farm return position while inside an area.</summary>
    public static Vector3 ResolveFarmPosition(Vector3 currentPosition)
    {
        return IsInArea ? _farmReturnPosition : currentPosition;
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!_isLoading || mode != LoadSceneMode.Additive || scene.name != _areaSceneName) return;

        SceneManager.sceneLoaded -= HandleSceneLoaded;
        _isLoading = false;
        _areaScene = scene;

        // Runs after Awake/OnEnable and before Start of the area objects, so AreaSwitch.Start / MineSystem.Start
        // already see the shifted positions and the area camera as Camera.main.
        Vector3 offset = GetOffsetForBuildIndex(scene.buildIndex);
        GameObject[] roots = scene.GetRootGameObjects();
        foreach (GameObject root in roots)
        {
            root.transform.position += offset;
        }

        SwitchToAreaPresentation(roots);
        // MineSystem enters at the generated map marker when its floor is ready.
        if (scene.name != "Mine") TeleportLocalPlayer(FindAreaStartPosition(roots, offset));
        if (PlayerMovement.instance != null) PlayerMovement.instance.SetMovementLocked(false);
    }

    // A Single-mode load (Play Solo door, disconnect, reload) replaces every scene, so the area state is stale.
    private static void HandleAnySceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single || !IsInArea) return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        ClearState();
    }

    private static void SwitchToAreaPresentation(GameObject[] areaRoots)
    {
        bool areaHasCamera = false;

        foreach (GameObject root in areaRoots)
        {
            if (root.GetComponentInChildren<Camera>(true) != null) areaHasCamera = true;

            // Main.unity already provides the EventSystem; a second one steals EventSystem.current.
            foreach (EventSystem areaEventSystem in root.GetComponentsInChildren<EventSystem>(true))
            {
                HideObject(areaEventSystem.gameObject);
            }
        }

        // Area HUD copies (the mine HUD) duplicate the Main.unity HUD that stays on screen.
        HideAreaDuplicates<HotbarController>(areaRoots);
        HideAreaDuplicates<StaminaUI>(areaRoots);
        HideAreaDuplicates<HealthUI>(areaRoots);

        if (areaHasCamera && _farmCamera != null && _farmCamera.gameObject.scene != _areaScene)
        {
            HideObject(_farmCamera.gameObject);
        }

        // Main.unity global lights would also light the area: the mine has its own global light,
        // and houses / stores were designed without lights (URP 2D then renders them unlit, as in Play Solo).
        HideFarmGlobalLights();

        // The farm minimap / world map would show the farm edge beside the area; Play Solo has no minimap inside either.
        foreach (MinimapUI minimap in Object.FindObjectsByType<MinimapUI>(FindObjectsInactive.Exclude))
        {
            if (minimap.gameObject.scene != _areaScene) HideObject(minimap.gameObject);
        }
    }

    private static void HideAreaDuplicates<T>(GameObject[] areaRoots) where T : Component
    {
        bool farmHasActiveCopy = false;
        foreach (T existing in Object.FindObjectsByType<T>(FindObjectsInactive.Exclude))
        {
            if (existing.gameObject.scene != _areaScene)
            {
                farmHasActiveCopy = true;
                break;
            }
        }
        if (!farmHasActiveCopy) return;

        foreach (GameObject root in areaRoots)
        {
            foreach (T duplicate in root.GetComponentsInChildren<T>(true))
            {
                // Never hide a scene root: it may also carry unrelated UI (toasts, shop panels).
                if (duplicate.transform.parent != null) HideObject(duplicate.gameObject);
            }
        }
    }

    private static void HideFarmGlobalLights()
    {
        foreach (Light2D farmLight in Object.FindObjectsByType<Light2D>(FindObjectsInactive.Exclude))
        {
            if (farmLight.lightType != Light2D.LightType.Global || farmLight.gameObject.scene == _areaScene) continue;
            HideObject(farmLight.gameObject);
        }
    }

    private static void HideObject(GameObject target)
    {
        if (target == null || !target.activeSelf) return;
        target.SetActive(false);
        _hiddenObjects.Add(target);
    }

    private static void RestoreFarm()
    {
        foreach (GameObject hidden in _hiddenObjects)
        {
            // Area objects are unloaded with their scene; only farm objects come back.
            if (hidden != null && hidden.scene != _areaScene) hidden.SetActive(true);
        }
        _hiddenObjects.Clear();

        if (_farmScreenFader != null) ScreenFader.Instance = _farmScreenFader;
    }

    // Start position inside the area: the AreaSwitch paired with the door just used, else the shifted scene origin.
    private static Vector3 FindAreaStartPosition(GameObject[] areaRoots, Vector3 offset)
    {
        string doorPair = AreaSwitch.currentScene;
        if (!string.IsNullOrEmpty(doorPair))
        {
            foreach (GameObject root in areaRoots)
            {
                foreach (AreaSwitch door in root.GetComponentsInChildren<AreaSwitch>(true))
                {
                    if (door.TransitionScene == doorPair && door.StartPoint != null) return door.StartPoint.position;
                }
            }
        }
        return offset;
    }

    // Owner-authoritative NetworkTransform: Teleport skips interpolation, so remote players never see the avatar fly across the map.
    private static void TeleportLocalPlayer(Vector3 position)
    {
        PlayerMovement player = PlayerMovement.instance;
        if (player == null) return;

        NetworkTransform networkTransform = player.GetComponentInParent<NetworkTransform>();
        Transform target = networkTransform != null ? networkTransform.transform : player.transform;
        position.z = target.position.z;

        if (networkTransform != null && networkTransform.IsSpawned && networkTransform.CanCommitToTransform)
        {
            networkTransform.Teleport(position, target.rotation, target.localScale);
            return;
        }

        target.position = position;
    }

    private static void HookSessionEvents()
    {
        NetworkSessionService.OnLocalClientDisconnected -= HandleLocalClientDisconnected;
        NetworkSessionService.OnLocalClientDisconnected += HandleLocalClientDisconnected;
        NetworkSessionService.OnSessionModeChanged -= HandleSessionModeChanged;
        NetworkSessionService.OnSessionModeChanged += HandleSessionModeChanged;
    }

    private static void HandleLocalClientDisconnected(ulong clientId)
    {
        LeaveAreaAfterSessionEnd();
    }

    private static void HandleSessionModeChanged(NetworkSessionService.SessionMode mode)
    {
        if (mode == NetworkSessionService.SessionMode.Offline) LeaveAreaAfterSessionEnd();
    }

    // The session ended while inside an area: bring the farm view back so the lobby / next session starts clean.
    private static void LeaveAreaAfterSessionEnd()
    {
        if (!IsInArea) return;
        if (_isLoading)
        {
            // The area is still streaming in: drop it as soon as it arrives instead of switching the view to it.
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _cancelledAreaSceneName = _areaSceneName;
            SceneManager.sceneLoaded -= UnloadCancelledArea;
            SceneManager.sceneLoaded += UnloadCancelledArea;
            if (PlayerMovement.instance != null) PlayerMovement.instance.SetMovementLocked(false);
            ClearState();
            return;
        }
        ExitToFarm();
    }

    private static void UnloadCancelledArea(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Additive || scene.name != _cancelledAreaSceneName) return;
        SceneManager.sceneLoaded -= UnloadCancelledArea;
        _cancelledAreaSceneName = null;

        // Deactivate before Start runs, otherwise area scripts (AreaSwitch, MineSystem) would move the player.
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            root.SetActive(false);
        }
        SceneManager.UnloadSceneAsync(scene);
    }

    // Late joiners must not load the host's area scene: NGO synchronizes every loaded scene unless this filter rejects it.
    private static void RegisterSceneSyncFilter()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || networkManager.SceneManager == null) return;
        networkManager.SceneManager.VerifySceneBeforeLoading = VerifySceneBeforeLoading;
    }

    private static bool VerifySceneBeforeLoading(int sceneIndex, string sceneName, LoadSceneMode loadSceneMode)
    {
        // Single-mode loads (Play Solo doors, BF-7) stay allowed; only additive copies of area scenes are local-only.
        return loadSceneMode != LoadSceneMode.Additive || sceneIndex <= 0;
    }

    private static Vector3 GetOffsetForBuildIndex(int buildIndex)
    {
        return new Vector3(Mathf.Max(0, buildIndex) * AreaSpacing, 0f, 0f);
    }

    private static bool IsInsideRegion(Vector3 worldPosition, int buildIndex)
    {
        return Mathf.Abs(worldPosition.x - buildIndex * AreaSpacing) <= AreaHalfExtent;
    }

    private static int GetBuildIndex(string sceneName)
    {
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(i);
            if (System.IO.Path.GetFileNameWithoutExtension(path) == sceneName) return i;
        }
        return -1;
    }

    private static void ResolveInstancedBuildIndices()
    {
        if (_instancedIndicesResolved) return;
        _instancedIndicesResolved = true;
        foreach (string sceneName in InstancedAreaSceneNames)
        {
            int index = GetBuildIndex(sceneName);
            if (index > 0) _instancedBuildIndices.Add(index);
        }
    }

    private static void ClearState()
    {
        _areaSceneName = null;
        _areaScene = default;
        _isLoading = false;
        _farmCamera = null;
        _farmScreenFader = null;
        _hiddenObjects.Clear();
    }
}
