using UnityEngine;
using UnityEngine.SceneManagement;

// Start chạy sau SaveManager: LoadGame đặt Player về vị trí trong file save (lúc ra khỏi nhà đó là toạ độ bên trong nhà),
// nên cửa phải đặt Player về startPoint sau cùng thì mới không bị nhảy ra chỗ khác trên map.
[DefaultExecutionOrder(100)]
public class AreaSwitch : MonoBehaviour
{
    [SerializeField] private string sceneToLoad;
    [Tooltip("Tên cặp cửa: cửa đi vào và cửa đi ra phải đặt cùng một tên (vd: House, FarmStore, FishStore).")]
    [SerializeField] private string transitionScene;
    [SerializeField] private Transform startPoint;

    public static string currentScene;

    // [MP-HOOK] BF-13: read by LocalAreaTransition to place the player at the paired door of a co-op area.
    public string TransitionScene => transitionScene;
    public Transform StartPoint => startPoint;

    // Enter Play Mode không reload domain -> xoá cửa vừa đi qua của lần Play trước.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCurrentScene()
    {
        currentScene = null;
    }

    private void Start()
    {
        if (!string.IsNullOrEmpty(currentScene) && transitionScene == currentScene &&
            PlayerMovement.instance != null && startPoint != null)
        {
            PlayerMovement.instance.transform.position = startPoint.position;
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;

        // [MP-HOOK] BF-6: remote avatars also carry the Player tag; only the local player's avatar uses the door.
        if (PlayerMovement.instance != null && collision.GetComponentInParent<PlayerMovement>() != PlayerMovement.instance) return;

        // [MP-HOOK] BF-7: check before saving.
        if (!NetworkSceneTransition.CanLoadScene(out string blockedReason))
        {
            RanchFeedback.Text(collision.transform.position + new Vector3(0f, 0.6f, 0f), "Chưa vào được khi đang chơi nhiều người", RanchFeedback.Warn);
            Debug.LogWarning($"[AreaSwitch] Cannot load '{sceneToLoad}': {blockedReason}");
            return;
        }

        if (SaveManager.Instance != null)
        {
            SaveManager.Instance.SaveGame();
        }
        else
        {
            // Đang ở scene phụ (indoor/store) không có SaveManager: vẫn lưu Inventory/Stats trước khi về Main,
            // nếu không LoadGame ở Main sẽ khôi phục Player từ save cũ và mất đồ vừa mua/nhận trong nhà.
            SaveManager.SaveFromNonMainScene();
        }

        currentScene = transitionScene;

        // [MP-HOOK] BF-7 / BF-13: networked sessions must not use SceneManager.LoadScene (the avatar would be destroyed).
        // In co-op this door's startPoint is where the player reappears on the farm when leaving the area.
        NetworkSceneTransition.LoadScene(sceneToLoad, startPoint != null ? startPoint.position : (Vector3?)null);
    }
}