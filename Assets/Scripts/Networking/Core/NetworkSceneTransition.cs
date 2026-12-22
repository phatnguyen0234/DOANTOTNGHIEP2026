using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Single entry point for full scene changes (Main.unity &lt;-&gt; interior scenes). BF-7, BF-13.
/// Offline: plain <see cref="SceneManager.LoadScene(string)"/>.
/// Play Solo: the house uses a local area to keep the farm clock and pending shipments alive.
/// Other destinations load through <see cref="NetworkSceneManager"/> so NGO keeps the player avatar
/// (spawned with DestroyWithScene = false) and spawns the in-scene NetworkObjects of the loaded scene
/// (WorldNetworkBridges, NetworkPlayerRegistry). A plain SceneManager.LoadScene destroys the avatar and
/// leaves the reloaded Main.unity bridges unspawned.
/// Co-op (any client, or a Relay / LOCAL host): a single-mode network load would move every player into the
/// same scene, so the area is loaded for the local player only through <see cref="LocalAreaTransition"/> (BF-13).
/// </summary>
public static class NetworkSceneTransition
{
    internal const string HouseScene = "indoor";

    /// <summary>
    /// Returns false (with an English reason for logs) when the current session cannot change scenes.
    /// </summary>
    public static bool CanLoadScene(out string reason)
    {
        reason = null;
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening)
        {
            return true;
        }

        // [BF-13] Co-op sessions change areas per player; nothing to block.
        if (LocalAreaTransition.ShouldUseLocalAreas())
        {
            return true;
        }

        if (!networkManager.IsServer)
        {
            reason = "Clients can only change scenes through local areas.";
            return false;
        }

        if (networkManager.ConnectedClientsIds.Count > 1)
        {
            reason = "Single-mode scene changes are disabled while other players are connected.";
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
    /// Loads <paramref name="sceneName"/>. Returns true when the load has started.
    /// <paramref name="farmReturnPosition"/> is where the player reappears on the farm after leaving a local area
    /// (defaults to the current player position).
    /// </summary>
    public static bool LoadScene(string sceneName, Vector3? farmReturnPosition = null)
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

        // [MP-HOOK] Keep the farm loaded for the Solo House door and reuse the paired local-area exit.
        bool soloHouseEntry = sceneName == HouseScene && AreaSwitch.currentScene == "House" &&
                              LocalAreaTransition.IsFarmScene("Main") &&
                              NetworkSessionService.Instance?.IsSolo == true;
        if (soloHouseEntry || LocalAreaTransition.ShouldUseLocalAreas())
        {
            if (LocalAreaTransition.IsFarmScene(sceneName))
            {
                return LocalAreaTransition.ExitToFarm();
            }

            Vector3 returnPosition = farmReturnPosition ??
                (PlayerMovement.instance != null ? PlayerMovement.instance.transform.position : Vector3.zero);
            return LocalAreaTransition.EnterArea(sceneName, returnPosition);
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
