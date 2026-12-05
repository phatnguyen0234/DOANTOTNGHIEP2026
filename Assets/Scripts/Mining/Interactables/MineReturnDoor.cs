using UnityEngine;

// Cửa thoát hầm đặt cạnh EntryPoint trong mỗi Mine Map Prefab (Layer 8: Interactable).
// Cho phép người chơi thoát khỏi hầm an toàn bất cứ lúc nào.
[RequireComponent(typeof(Collider2D))]
public class MineReturnDoor : MonoBehaviour, IInteractable
{
    [SerializeField, Min(0.5f)] private float maxInteractDistance = 2.2f;

    public string InteractionPrompt => "Rời khỏi Hầm Mỏ";

    public bool CanInteract(GameObject interactor)
    {
        if (interactor == null) return false;
        if (MineSystem.Instance == null || MineSystem.Instance.IsTransitioning) return false;
        return Vector2.Distance(interactor.transform.position, transform.position) <= maxInteractDistance;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        MineSystem.Instance.ExitMineToFarm();
    }
}
