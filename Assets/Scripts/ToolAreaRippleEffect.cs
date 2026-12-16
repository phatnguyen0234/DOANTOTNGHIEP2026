using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public enum RipplePatternMode
{
    RadialExpand = 0,
    SpiralSweep = 1
}

public enum SweepDirection
{
    CounterClockwise = 0,
    Clockwise = 1
}

/// <summary>
/// Post-click Tilemap ripple highlight that visualizes a tool's ToolAreaMatrix footprint
/// using either a decelerating radial expansion or a CCW/CW spiral sweep.
/// Completely decoupled from highlightTileMap so per-frame ClearAllTiles() never interrupts it.
/// </summary>
public class ToolAreaRippleEffect : MonoBehaviour
{
    private const float TwoPi = Mathf.PI * 2f;
    private const float OutwardDecelerationPower = 1.35f;
    private const float RadialSpiralBias = 0.22f;
    private const float FootprintAlphaMultiplier = 0.45f;

    [Header("Ripple Highlight Settings")]
    [Tooltip("Dedicated Tilemap for post-click ripples (auto-cloned from highlightTileMap if unassigned).")]
    [SerializeField] private Tilemap rippleTileMap;

    [Tooltip("TileBase used to render each highlighted cell (falls back to greenTile if unassigned).")]
    [SerializeField] private TileBase rippleTile;

    [Tooltip("Highlight color for actionable cells (non-actionable footprint cells use 45% of this alpha).")]
    [SerializeField] private Color highlightColor = new Color(0.25f, 0.95f, 0.45f, 0.75f);

    [Tooltip("Propagation speed in tiles per second (higher = faster expansion or spiral sweep).")]
    [SerializeField, Range(1f, 30f)] private float spreadSpeed = 12f;

    [Tooltip("Total visible fade duration in seconds per cell after activation.")]
    [SerializeField, Range(0.05f, 1.0f)] private float fadeDuration = 0.25f;

    private struct CellRippleState
    {
        public Color baseColor;
        public float startDelay;
        public float elapsed;
        public bool tilePlaced;
    }

    private readonly Dictionary<Vector3Int, CellRippleState> _activeCells = new Dictionary<Vector3Int, CellRippleState>();
    private readonly List<Vector3Int> _keysBuffer = new List<Vector3Int>();
    private readonly List<Vector3Int> _matrixBuffer = new List<Vector3Int>();
    private readonly List<float> _spiralScores = new List<float>();

    private Tilemap _referenceTileMap;

    /// <summary>
    /// Binds the reference Tilemap (used to auto-clone ToolRippleTilemap if needed) and fallback TileBase.
    /// </summary>
    public void Initialize(Tilemap referenceHighlightTileMap, TileBase fallbackTile)
    {
        _referenceTileMap = referenceHighlightTileMap;

        if (rippleTile == null && fallbackTile != null)
        {
            rippleTile = fallbackTile;
        }

        EnsureRippleTileMap();
    }

    /// <summary>
    /// World-space convenience entry point for external scripts without Tilemap cell math.
    /// </summary>
    public void TriggerAreaRipple(
        Vector3 worldOrigin,
        Vector2 swingDirection,
        ToolAreaMatrix matrix,
        RipplePatternMode pattern = RipplePatternMode.RadialExpand,
        SweepDirection direction = SweepDirection.CounterClockwise)
    {
        if (!EnsureRippleTileMap() || rippleTile == null) return;

        Vector3Int originCell = rippleTileMap.WorldToCell(worldOrigin);
        matrix.GetTargetCells(originCell, swingDirection, _matrixBuffer);
        if (_matrixBuffer.Count == 0)
        {
            _matrixBuffer.Add(originCell);
        }

        PlayRipple(originCell, _matrixBuffer, swingDirection, pattern, direction, null);
    }

    /// <summary>
    /// Starts a post-click ripple over <paramref name="matrixCells"/> centered around <paramref name="originCell"/>.
    /// </summary>
    public void PlayRipple(
        Vector3Int originCell,
        IReadOnlyList<Vector3Int> matrixCells,
        Vector2 swingDirection,
        RipplePatternMode pattern,
        SweepDirection direction,
        HashSet<Vector3Int> validCells = null)
    {
        if (matrixCells == null || matrixCells.Count == 0) return;
        if (!EnsureRippleTileMap() || rippleTile == null) return;

        if (pattern == RipplePatternMode.SpiralSweep)
        {
            ScheduleSpiralSweep(originCell, matrixCells, swingDirection, direction, validCells);
        }
        else
        {
            ScheduleRadialExpand(originCell, matrixCells, validCells);
        }
    }

    private void ScheduleRadialExpand(
        Vector3Int originCell,
        IReadOnlyList<Vector3Int> matrixCells,
        HashSet<Vector3Int> validCells)
    {
        float stepDelay = 1f / Mathf.Max(1f, spreadSpeed);

        for (int i = 0; i < matrixCells.Count; i++)
        {
            Vector3Int cell = matrixCells[i];
            float dist = Vector2.Distance(new Vector2(cell.x, cell.y), new Vector2(originCell.x, originCell.y));
            float delay = dist <= 0.001f ? 0f : stepDelay * Mathf.Pow(dist, OutwardDecelerationPower);

            UpsertCellState(cell, delay, validCells);
        }
    }

    private void ScheduleSpiralSweep(
        Vector3Int originCell,
        IReadOnlyList<Vector3Int> matrixCells,
        Vector2 swingDirection,
        SweepDirection direction,
        HashSet<Vector3Int> validCells)
    {
        float startAngle = swingDirection.sqrMagnitude > 0.0001f
            ? Mathf.Atan2(swingDirection.y, swingDirection.x)
            : 0f;

        _spiralScores.Clear();
        float maxScore = 0f;

        for (int i = 0; i < matrixCells.Count; i++)
        {
            Vector3Int cell = matrixCells[i];
            Vector2 delta = new Vector2(cell.x - originCell.x, cell.y - originCell.y);
            float dist = delta.magnitude;

            if (dist <= 0.001f)
            {
                _spiralScores.Add(0f);
                continue;
            }

            float angle = Mathf.Atan2(delta.y, delta.x);
            float rawDelta = direction == SweepDirection.CounterClockwise
                ? (angle - startAngle)
                : (startAngle - angle);
            float wrappedAngle = ((rawDelta % TwoPi) + TwoPi) % TwoPi;

            float score = wrappedAngle + RadialSpiralBias * dist;
            _spiralScores.Add(score);
            if (score > maxScore) maxScore = score;
        }

        float sweepDuration = Mathf.Clamp(2.8f / Mathf.Max(1f, spreadSpeed), 0.08f, 0.8f);
        float invMax = maxScore > 0.0001f ? (1f / maxScore) : 0f;

        for (int i = 0; i < matrixCells.Count; i++)
        {
            float normalized = _spiralScores[i] * invMax;
            float delay = normalized * sweepDuration;
            UpsertCellState(matrixCells[i], delay, validCells);
        }
    }

    private void UpsertCellState(Vector3Int cell, float delay, HashSet<Vector3Int> validCells)
    {
        bool isValid = validCells == null || validCells.Contains(cell);
        Color targetColor = highlightColor;
        if (!isValid)
        {
            targetColor.a *= FootprintAlphaMultiplier;
        }

        if (_activeCells.TryGetValue(cell, out CellRippleState existing) && existing.tilePlaced)
        {
            rippleTileMap.SetTile(cell, null);
        }

        _activeCells[cell] = new CellRippleState
        {
            baseColor = targetColor,
            startDelay = Mathf.Max(0f, delay),
            elapsed = 0f,
            tilePlaced = false
        };
    }

    private void Update()
    {
        if (_activeCells.Count == 0 || rippleTileMap == null || rippleTile == null) return;

        float dt = Time.deltaTime;
        float totalVisible = Mathf.Max(0.05f, fadeDuration);
        float fadeInDur = totalVisible * 0.15f;
        float holdDur = totalVisible * 0.25f;
        float fadeOutDur = totalVisible * 0.60f;

        _keysBuffer.Clear();
        foreach (Vector3Int key in _activeCells.Keys)
        {
            _keysBuffer.Add(key);
        }

        for (int i = 0; i < _keysBuffer.Count; i++)
        {
            Vector3Int cell = _keysBuffer[i];
            CellRippleState state = _activeCells[cell];
            state.elapsed += dt;

            if (state.elapsed < state.startDelay)
            {
                _activeCells[cell] = state;
                continue;
            }

            float localT = state.elapsed - state.startDelay;
            if (localT >= totalVisible)
            {
                if (state.tilePlaced)
                {
                    rippleTileMap.SetTile(cell, null);
                }
                _activeCells.Remove(cell);
                continue;
            }

            float alphaFactor;
            if (localT < fadeInDur)
            {
                alphaFactor = fadeInDur > 0.0001f ? (localT / fadeInDur) : 1f;
            }
            else if (localT < fadeInDur + holdDur)
            {
                alphaFactor = 1f;
            }
            else
            {
                float fadeOutT = localT - fadeInDur - holdDur;
                alphaFactor = fadeOutDur > 0.0001f ? (1f - (fadeOutT / fadeOutDur)) : 0f;
            }

            if (!state.tilePlaced)
            {
                rippleTileMap.SetTile(cell, rippleTile);
                rippleTileMap.SetTileFlags(cell, TileFlags.None);
                state.tilePlaced = true;
            }

            Color c = state.baseColor;
            c.a = state.baseColor.a * Mathf.Clamp01(alphaFactor);
            rippleTileMap.SetColor(cell, c);
            _activeCells[cell] = state;
        }
    }

    private void OnDisable()
    {
        if (rippleTileMap != null && _activeCells.Count > 0)
        {
            foreach (Vector3Int cell in _activeCells.Keys)
            {
                rippleTileMap.SetTile(cell, null);
            }
        }
        _activeCells.Clear();
    }

    private bool EnsureRippleTileMap()
    {
        if (rippleTileMap != null) return true;
        if (_referenceTileMap == null) return false;

        Transform parent = _referenceTileMap.transform.parent;
        GameObject cloneObj = new GameObject("ToolRippleTilemap");
        cloneObj.transform.SetParent(parent, false);
        cloneObj.transform.localPosition = _referenceTileMap.transform.localPosition;
        cloneObj.transform.localRotation = _referenceTileMap.transform.localRotation;
        cloneObj.transform.localScale = _referenceTileMap.transform.localScale;

        rippleTileMap = cloneObj.AddComponent<Tilemap>();
        TilemapRenderer rippleRenderer = cloneObj.AddComponent<TilemapRenderer>();

        TilemapRenderer refRenderer = _referenceTileMap.GetComponent<TilemapRenderer>();
        if (refRenderer != null)
        {
            rippleRenderer.sortingLayerID = refRenderer.sortingLayerID;
            rippleRenderer.sortingOrder = refRenderer.sortingOrder + 1;
            rippleRenderer.sharedMaterial = refRenderer.sharedMaterial;
        }

        return true;
    }
}
