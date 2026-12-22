using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>
/// Minimap for the main area. Renders a camera view to a RawImage and tracks player/icons.
/// Automatically unloads when the Main scene unloads.
/// </summary>
public class MinimapUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Camera minimapCamera;
    [SerializeField] private RectTransform mapView;
    // [MP-HOOK] BF-1: restored after S1-T8c removed it; only this icon follows the player, never mapView itself.
    [Tooltip("Local player icon: child of MapView, anchor & pivot centered.")]
    [SerializeField] private RectTransform playerIcon;
    [SerializeField] private GameObject worldMapPanel;
    [SerializeField] private KeyCode worldMapKey = KeyCode.M;

    [Header("Auto Fit")]
    [SerializeField] private TilemapRenderer fitTarget;
    [SerializeField, Min(0f)] private float padding = 1f;

    [Header("Follow Player")]
    [SerializeField] private bool followPlayer = true;
    [SerializeField, Min(1f)] private float followSize = 15f;

    // Icon tracking: target -> icon
    private readonly Dictionary<Transform, RectTransform> _icons = new Dictionary<Transform, RectTransform>();
    private readonly List<Transform> _removeBuffer = new List<Transform>();

    // [MP-HOOK] Expose the standalone world map to local gameplay input guards.
    internal bool IsWorldMapOpen => worldMapPanel != null && worldMapPanel.activeInHierarchy;

    private Bounds _mapBounds;
    private bool _hasMapBounds;

    private void OnEnable()
    {
        if (minimapCamera != null)
        {
            minimapCamera.enabled = true;
        }
    }

    private void OnDisable()
    {
        if (minimapCamera != null)
        {
            minimapCamera.enabled = false;
        }
    }

    private void Start()
    {
        FitCameraToMap();
    }

    private void Update()
    {
        // [MP-HOOK] Only allow the gameplay map shortcut when input is eligible.
        if (worldMapPanel != null && GameplayInputGate.CanRead && Input.GetKeyDown(worldMapKey))
        {
            worldMapPanel.SetActive(!worldMapPanel.activeSelf);
        }
    }

    private void LateUpdate()
    {
        // Get local player via PlayerNetworkAvatar
        var localPlayer = PlayerNetworkAvatar.LocalInstance?.transform;
        if (followPlayer)
        {
            FollowTarget(localPlayer);
        }

        // [MP-HOOK] BF-1: move the player icon (child of mapView), not mapView, which shifted/hid the whole map.
        UpdateIcon(localPlayer, playerIcon);

        // Update other icons
        _removeBuffer.Clear();
        foreach (var pair in _icons)
        {
            if (pair.Key == null)
            {
                _removeBuffer.Add(pair.Key);
                continue;
            }
            UpdateIcon(pair.Key, pair.Value);
        }
        foreach (var target in _removeBuffer)
        {
            if (_icons.TryGetValue(target, out var icon))
            {
                Destroy(icon.gameObject);
            }
            _icons.Remove(target);
        }
    }

    /// <summary>
    /// Register an icon for a world object. Icon must be a child of mapView with anchor/pivot centered.
    /// </summary>
    public void AddIcon(Transform target, RectTransform icon)
    {
        if (target == null || icon == null) return;
        _icons[target] = icon;
    }

    public void RemoveIcon(Transform target)
    {
        _icons.Remove(target);
    }

    private void FitCameraToMap()
    {
        if (minimapCamera == null || fitTarget == null) return;

        Bounds bounds = fitTarget.bounds;
        bounds.Expand(padding * 2f);
        _mapBounds = bounds;
        _hasMapBounds = true;

        if (followPlayer)
        {
            minimapCamera.orthographicSize = followSize;
        } else
        {
            minimapCamera.transform.position = new Vector3(bounds.center.x, bounds.center.y, minimapCamera.transform.position.z);
            float sizeByHeight = bounds.extents.y;
            float sizeByWidth = bounds.extents.x / minimapCamera.aspect;
            minimapCamera.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);
        }
    }

    private void FollowTarget(Transform target)
    {
        if (minimapCamera == null || target == null) return;

        Vector3 position = target.position;

        if (_hasMapBounds)
        {
            float halfHeight = minimapCamera.orthographicSize;
            float halfWidth = halfHeight * minimapCamera.aspect;
            position.x = ClampAxis(position.x, _mapBounds.min.x + halfWidth, _mapBounds.max.x - halfWidth, _mapBounds.center.x);
            position.y = ClampAxis(position.y, _mapBounds.min.y + halfHeight, _mapBounds.max.y - halfHeight, _mapBounds.center.y);
        }

        minimapCamera.transform.position = new Vector3(position.x, position.y, minimapCamera.transform.position.z);
    }

    private float ClampAxis(float value, float min, float max, float center)
    {
        return min > max ? center : Mathf.Clamp(value, min, max);
    }

    private void UpdateIcon(Transform target, RectTransform icon)
    {
        if (icon == null) return;

        bool visible = target != null && minimapCamera != null && mapView != null;
        Vector3 viewportPos = Vector3.zero;

        if (visible)
        {
            viewportPos = minimapCamera.WorldToViewportPoint(target.position);
            visible = viewportPos.x >= 0f && viewportPos.x <= 1f && viewportPos.y >= 0f && viewportPos.y <= 1f;
        }

        icon.gameObject.SetActive(visible);
        if (!visible) return;

        Rect rect = mapView.rect;
        icon.anchoredPosition = new Vector2(
            (viewportPos.x - 0.5f) * rect.width,
            (viewportPos.y - 0.5f) * rect.height);
    }
}