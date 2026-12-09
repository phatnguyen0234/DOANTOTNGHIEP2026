using UnityEngine;

/// <summary>
/// Follows a target player with clamping to world boundaries. Each player has their own camera.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    [Header("Target & Clamping")]
    [SerializeField] private Transform clampMin;
    [SerializeField] private Transform clampMax;
    private Transform _target;
    private Camera _cam;
    private float _halfWidth, _halfHeight;

    private void Awake()
    {
        _cam = GetComponent<Camera>();
        UpdateCameraSize();
    }

    // [MP-HOOK] Unparent clamp bounds if they are children of the camera
    private void Start()
    {
        if (clampMin != null && clampMin.parent == transform) clampMin.SetParent(null);
        if (clampMax != null && clampMax.parent == transform) clampMax.SetParent(null);
    }

    public void Initialize(Transform target)
    {
        _target = target;
        UpdateCameraSize();
    }

    private void UpdateCameraSize()
    {
        if (_cam != null)
        {
            _halfHeight = _cam.orthographicSize;
            _halfWidth = _halfHeight * _cam.aspect;
        }
    }

    private void LateUpdate()
    {
        // [MP-HOOK] Lazily bind to local player once spawned
        if (_target == null || !_target.gameObject.activeInHierarchy)
        {
            PlayerNetworkAvatar localAvatar = PlayerNetworkAvatar.LocalInstance;
            if (localAvatar != null && localAvatar.gameObject.activeInHierarchy)
            {
                _target = localAvatar.transform;
            }
            else if (PlayerMovement.Instance != null && PlayerMovement.Instance.gameObject.activeInHierarchy)
            {
                _target = PlayerMovement.Instance.transform;
            }
            else
            {
                _target = null;
                return;
            }
        }

        Vector3 targetPos = _target.position;
        float clampedX = (clampMin != null && clampMax != null)
            ? Mathf.Clamp(targetPos.x, clampMin.position.x + _halfWidth, clampMax.position.x - _halfWidth)
            : targetPos.x;
        float clampedY = (clampMin != null && clampMax != null)
            ? Mathf.Clamp(targetPos.y, clampMin.position.y + _halfHeight, clampMax.position.y - _halfHeight)
            : targetPos.y;
        Vector3 newPos = new Vector3(clampedX, clampedY, transform.position.z);

        transform.position = newPos;
    }

    // Called when window resizes to update clamping dimensions
    private void OnRectTransformDimensionsChange()
    {
        UpdateCameraSize();
    }
}