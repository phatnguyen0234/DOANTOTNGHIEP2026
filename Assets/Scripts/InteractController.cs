using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Handles player interaction raycasts. Attached to the player's main camera.
/// </summary>
public class InteractController : MonoBehaviour
{
    [Header("Interaction Settings")]
    [SerializeField] private LayerMask interactableMask;
    [SerializeField, Min(0.5f)] private float keyInteractRadius = 2f;
    private Camera _mainCamera;

    private void Awake()
    {
        _mainCamera = GetComponent<Camera>();
        if (_mainCamera == null)
        {
            _mainCamera = Camera.main;
        }
    }

    private void Update()
    {
        // [MP-HOOK] Only read gameplay input in an active session.
        if (!GameplayInputGate.CanRead) return;

        // [MP-HOOK] Gate interaction input to the local owning player in multiplayer.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsSpawned || !netObj.IsOwner) return;
        }

        if (Input.GetMouseButtonDown(1))
        {
            // [MP-HOOK] Block same-frame interaction after structure placement and defer while holding a placeable.
            if (Time.frameCount == FarmInputController.LastPlacementFrame) return;
            FarmInputController farmInput = GetComponentInParent<FarmInputController>();
            if (farmInput != null && farmInput.IsHoldingPlaceableItem()) return;
            TryInteract();
        }
        else if (Input.GetKeyDown(KeyCode.E))
        {
            TryInteractNearby();
        }
    }

    private void TryInteract()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
            return;
        }

        // [MP-HOOK] BF-13: the farm camera is switched off inside a co-op area; use the area camera instead.
        if (_mainCamera == null || !_mainCamera.isActiveAndEnabled) _mainCamera = Camera.main;
        if (_mainCamera == null) return;

        Vector3 mouseWorldPos = _mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorldPos.z = 0;

        Collider2D[] hits = Physics2D.OverlapPointAll(mouseWorldPos, interactableMask);
        for (int i = 0; i < hits.Length; i++)
        {
            IInteractable interactable = hits[i].GetComponent<IInteractable>() ?? hits[i].GetComponentInParent<IInteractable>();
            if (interactable != null && interactable.CanInteract(gameObject))
            {
                interactable.Interact(gameObject);
                break;
            }
        }
    }

    private void TryInteractNearby()
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, keyInteractRadius, interactableMask);
        IInteractable closest = null;
        float closestDistSq = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            IInteractable candidate = hits[i].GetComponent<IInteractable>() ?? hits[i].GetComponentInParent<IInteractable>();
            if (candidate == null || !candidate.CanInteract(gameObject)) continue;

            float distSq = (hits[i].transform.position - transform.position).sqrMagnitude;
            if (distSq < closestDistSq)
            {
                closestDistSq = distSq;
                closest = candidate;
            }
        }

        closest?.Interact(gameObject);
    }
}