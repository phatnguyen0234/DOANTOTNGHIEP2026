using UnityEngine;

/// <summary>Applies a desktop cursor for the local gameplay session.</summary>
[DisallowMultipleComponent]
public sealed class GameCursorController : MonoBehaviour
{
    [Header("Game Cursor")]
    [Tooltip("Import as a Cursor texture. Leave empty to use the default cursor.")]
    [SerializeField] private Texture2D cursorTexture;
    [Tooltip("Click position in pixels from the texture's top-left corner.")]
    [SerializeField] private Vector2Int hotspot;

    private bool hasCustomCursor;
    private Texture2D appliedTexture;
    private Vector2Int appliedHotspot;

    private void Update()
    {
        if (!GameplayInputGate.IsSessionActive || PlayerNetworkAvatar.LocalInstance == null ||
            cursorTexture == null)
        {
            RestoreDefault();
            return;
        }

        Vector2Int clampedHotspot = new Vector2Int(
            Mathf.Clamp(hotspot.x, 0, cursorTexture.width - 1),
            Mathf.Clamp(hotspot.y, 0, cursorTexture.height - 1));
        if (hasCustomCursor && appliedTexture == cursorTexture && appliedHotspot == clampedHotspot) return;

        Cursor.SetCursor(cursorTexture, clampedHotspot, CursorMode.Auto);
        appliedTexture = cursorTexture;
        appliedHotspot = clampedHotspot;
        hasCustomCursor = true;
    }

    private void OnDisable() => RestoreDefault();

    private void RestoreDefault()
    {
        if (!hasCustomCursor) return;
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        hasCustomCursor = false;
        appliedTexture = null;
    }
}
