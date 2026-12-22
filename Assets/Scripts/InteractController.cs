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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool trace = MineDoorTrace.IsClickFrame;
        if (trace) MineDoorTrace.ControllerUpdate(this);
#endif
        // [MP-HOOK] Only read gameplay input in an active session.
        if (!GameplayInputGate.CanRead)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (trace) MineDoorTrace.Record(GameplayInputGate.IsSessionActive ? "GATE textInput" : "GATE session");
#endif
            return;
        }

        // [MP-HOOK] Gate interaction input to the local owning player in multiplayer.
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
        {
            NetworkObject netObj = GetComponentInParent<NetworkObject>();
            if (netObj == null || !netObj.IsSpawned || !netObj.IsOwner)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (trace) MineDoorTrace.Record("GATE missing, unspawned or non-owner NetworkObject");
#endif
                return;
            }
        }

        if (Input.GetMouseButtonDown(1))
        {
            // [MP-HOOK] Block same-frame interaction after structure placement and defer while holding a placeable.
            if (Time.frameCount == FarmInputController.LastPlacementFrame)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (trace) MineDoorTrace.Record("GATE sameFramePlacement");
#endif
                return;
            }
            FarmInputController farmInput = GetComponentInParent<FarmInputController>();
            if (farmInput != null && farmInput.IsHoldingPlaceableItem())
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (trace) MineDoorTrace.Record("GATE holdingPlaceable");
#endif
                return;
            }
            TryInteract();
        }
        else if (Input.GetKeyDown(KeyCode.E))
        {
            TryInteractNearby();
        }
    }

    private void TryInteract()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool trace = MineDoorTrace.IsClickFrame;
#endif
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (trace) MineDoorTrace.Record($"GATE pointerOverUI target={MineDoorTrace.PointerTarget()}");
#endif
            return;
        }

        // [MP-HOOK] BF-13: the farm camera is switched off inside a co-op area; use the area camera instead.
        if (_mainCamera == null || !_mainCamera.isActiveAndEnabled) _mainCamera = Camera.main;
        if (_mainCamera == null)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (trace) MineDoorTrace.Record("GATE missingCamera");
#endif
            return;
        }

        Vector3 mouseWorldPos = _mainCamera.ScreenToWorldPoint(Input.mousePosition);
        mouseWorldPos.z = 0;

        Collider2D[] hits = Physics2D.OverlapPointAll(mouseWorldPos, interactableMask);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (trace) MineDoorTrace.Record($"HIT_QUERY camera={_mainCamera.name} world={mouseWorldPos:F3} " +
            $"mask={interactableMask.value} count={hits.Length}");
#endif
        for (int i = 0; i < hits.Length; i++)
        {
            IInteractable interactable = hits[i].GetComponent<IInteractable>() ?? hits[i].GetComponentInParent<IInteractable>();
            bool accepted = interactable != null && interactable.CanInteract(gameObject);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (trace && (i < 12 || accepted))
                MineDoorTrace.Record($"HIT index={i} object={hits[i].name} layer={hits[i].gameObject.layer} " +
                    $"trigger={hits[i].isTrigger} handler={interactable?.GetType().Name ?? "-"} accepted={accepted}");
#endif
            if (accepted)
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (trace) MineDoorTrace.Record($"DISPATCH index={i} handler={interactable.GetType().Name}");
#endif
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
