using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Single entry point for full scene changes (Main.unity &lt;-&gt; interior scenes). BF-7.
/// Offline: plain <see cref="SceneManager.LoadScene(string)"/>.
/// Networked: the server loads through <see cref="NetworkSceneManager"/> so NGO keeps the player avatars
/// (spawned with DestroyWithScene = false) and spawns the in-scene NetworkObjects of the loaded scene
/// (WorldNetworkBridges, NetworkPlayerRegistry). A plain SceneManager.LoadScene destroys the avatar and
/// leaves the reloaded Main.unity bridges unspawned.
/// Until Sprint 5 (per-player areas, S5-T1) a scene change is only allowed while the host is alone in the session,
/// because a single-mode network scene load moves every connected client into the same scene.
/// </summary>
public static class NetworkSceneTransition
{
    /// <summary>
    /// Returns false (with an English reason for logs) when the current session cannot change scenes yet.
    /// </summary>
    public static bool CanLoadScene(out string reason)
    {
        reason = null;
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening)
        {
            return true;
        }

        if (!networkManager.IsServer)
        {
            reason = "Clients cannot change scenes until per-player areas are implemented (S5-T1).";
            return false;
        }

        if (networkManager.ConnectedClientsIds.Count > 1)
        {
            reason = "Scene changes are disabled while other players are connected (S5-T1).";
            return false;
        }

        if (!networkManager.NetworkConfig.EnableSceneManagement || networkManager.SceneManager == null)
        {
            reason = "NetworkManager scene management is disabled.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Loads <paramref name="sceneName"/> in single mode. Returns true when the load has started.
    /// </summary>
    public static bool LoadScene(string sceneName)
    {
        if (!CanLoadScene(out string reason))
        {
            Debug.LogWarning($"[NetworkSceneTransition] Scene change to '{sceneName}' blocked: {reason}");
            return false;
        }

        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening)
        {
            SceneManager.LoadScene(sceneName);
            return true;
        }

        SceneEventProgressStatus status = networkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
        if (status != SceneEventProgressStatus.Started)
        {
            Debug.LogWarning($"[NetworkSceneTransition] NetworkSceneManager did not load '{sceneName}': {status}");
            return false;
        }

        return true;
    }
}
