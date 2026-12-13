using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Serializable resizable area matrix using 0/1 row strings for direct editing in the Unity Inspector.
/// The center cell (cols / 2, rows / 2) maps to the interaction origin cell.
/// Row 0 is the furthest forward row; the last row is the furthest back.
/// </summary>
[Serializable]
public struct ToolAreaMatrix
{
    [Tooltip("Matrix width (number of columns).")]
    [SerializeField, Min(1)] private int cols;

    [Tooltip("Matrix height (number of rows).")]
    [SerializeField, Min(1)] private int rows;

    [Tooltip("Rows from front (index 0) to back. Use 1 for active cells, 0 for inactive cells.")]
    [SerializeField] private List<string> matrixRows;

    public int Cols => Mathf.Max(1, cols);
    public int Rows => Mathf.Max(1, rows);

    public static ToolAreaMatrix CreateDefault(int width = 3, int height = 3)
    {
        ToolAreaMatrix matrix = new ToolAreaMatrix
        {
            cols = Mathf.Max(1, width),
            rows = Mathf.Max(1, height),
            matrixRows = new List<string>()
        };
        matrix.Normalize();
        return matrix;
    }

    public bool IsCellEnabled(int col, int row)
    {
        if (matrixRows == null || row < 0 || row >= Rows || col < 0 || col >= Cols)
        {
            return false;
        }

        if (row >= matrixRows.Count) return false;
        return ParseCellAt(matrixRows[row], col);
    }

    public bool IsSingleCenterTile()
    {
        int centerCol = Cols / 2;
        int centerRow = Rows / 2;

        for (int r = 0; r < Rows; r++)
        {
            for (int c = 0; c < Cols; c++)
            {
                bool expected = r == centerRow && c == centerCol;
                if (IsCellEnabled(c, r) != expected)
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Populates <paramref name="results"/> with world cell coordinates centered on <paramref name="originCell"/>
    /// and rotated according to <paramref name="facingDirection"/>.
    /// </summary>
    public void GetTargetCells(Vector3Int originCell, Vector2 facingDirection, List<Vector3Int> results)
    {
        results.Clear();
        int width = Cols;
        int height = Rows;
        int centerCol = width / 2;
        int centerRow = height / 2;

        Vector3Int forwardDir = SnapToCardinal(facingDirection);
        Vector3Int rightDir = new Vector3Int(forwardDir.y, -forwardDir.x, 0);

        for (int r = 0; r < height; r++)
        {
            for (int c = 0; c < width; c++)
            {
                if (!IsCellEnabled(c, r)) continue;

                int lateralOffset = c - centerCol;
                int forwardOffset = centerRow - r;
                Vector3Int worldCell = originCell + rightDir * lateralOffset + forwardDir * forwardOffset;
                results.Add(worldCell);
            }
        }
    }

    public void Normalize()
    {
        int width = Mathf.Clamp(cols <= 0 ? 3 : cols, 1, 15);
        int height = Mathf.Clamp(rows <= 0 ? 3 : rows, 1, 15);
        cols = width;
        rows = height;

        if (matrixRows == null)
        {
            matrixRows = new List<string>();
        }

        bool wasEmpty = matrixRows.Count == 0;

        while (matrixRows.Count < height)
        {
            matrixRows.Add(BuildZeroRow(width));
        }

        if (matrixRows.Count > height)
        {
            matrixRows.RemoveRange(height, matrixRows.Count - height);
        }

        int centerCol = width / 2;
        int centerRow = height / 2;

        for (int r = 0; r < height; r++)
        {
            string defaultRow = (wasEmpty && r == centerRow)
                ? BuildSingleCenterRow(width, centerCol)
                : BuildZeroRow(width);
            matrixRows[r] = NormalizeRow(matrixRows[r], width, defaultRow);
        }
    }

    private static string BuildZeroRow(int width)
    {
        char[] tokens = new char[width * 2 - 1];
        for (int i = 0; i < tokens.Length; i++)
        {
            tokens[i] = (i % 2 == 0) ? '0' : ' ';
        }
        return new string(tokens);
    }

    private static string BuildSingleCenterRow(int width, int centerCol)
    {
        char[] tokens = new char[width * 2 - 1];
        for (int i = 0; i < width; i++)
        {
            tokens[i * 2] = (i == centerCol) ? '1' : '0';
            if (i < width - 1) tokens[i * 2 + 1] = ' ';
        }
        return new string(tokens);
    }

    private static bool ParseCellAt(string rowStr, int col)
    {
        if (string.IsNullOrEmpty(rowStr)) return false;

        int digitIndex = 0;
        for (int i = 0; i < rowStr.Length; i++)
        {
            char c = rowStr[i];
            if (c != '0' && c != '1') continue;

            if (digitIndex == col)
            {
                return c == '1';
            }
            digitIndex++;
        }
        return false;
    }

    private static string NormalizeRow(string raw, int width, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;

        char[] digits = new char[width];
        for (int i = 0; i < width; i++) digits[i] = '0';

        int count = 0;
        for (int i = 0; i < raw.Length && count < width; i++)
        {
            char c = raw[i];
            if (c == '0' || c == '1')
            {
                digits[count++] = c;
            }
        }

        char[] formatted = new char[width * 2 - 1];
        for (int i = 0; i < width; i++)
        {
            formatted[i * 2] = digits[i];
            if (i < width - 1) formatted[i * 2 + 1] = ' ';
        }
        return new string(formatted);
    }

    private static Vector3Int SnapToCardinal(Vector2 direction)
    {
        if (direction == Vector2.zero)
        {
            return Vector3Int.down;
        }

        if (Mathf.Abs(direction.x) >= Mathf.Abs(direction.y))
        {
            return direction.x > 0f ? Vector3Int.right : Vector3Int.left;
        }

        return direction.y > 0f ? Vector3Int.up : Vector3Int.down;
    }
}

/// <summary>
/// Per-tool configuration entry inside ToolConfigDatabase.
/// Shares staminaCost, resourceDamage (applied to Tree/Rock/Bush), actionCooldown, and resizable areaMatrix.
/// </summary>
[Serializable]
public class ToolConfigEntry
{
    [Tooltip("Tool ItemData asset (Hoe, Axe, Pickaxe, Sickle, Watering Can, etc.).")]
    [SerializeField] private ItemData itemData;

    [Header("Shared Tool Stats")]
    [Tooltip("Stamina consumed per tool use/swing.")]
    [SerializeField, Min(0f)] private float staminaCost = 2f;

    [Tooltip("Physical damage dealt to creatures/enemies (typically 5-10).")]
    [SerializeField, Min(0)] private int creatureDamage = 5;

    [FormerlySerializedAs("damage")]
    [Tooltip("Damage dealt to the tool's specific target resource (Axe -> Tree, Pickaxe -> Rock, Sickle -> Bush).")]
    [SerializeField, Min(0)] private int resourceDamage = 35;

    [Tooltip("Optional cooldown between tool uses in seconds (0 = use default).")]
    [SerializeField, Min(0f)] private float actionCooldown = 0f;

    [Header("Resizable Area Matrix (Center = Interaction Origin, 1 = Active, 0 = Inactive)")]
    [SerializeField] private ToolAreaMatrix areaMatrix = ToolAreaMatrix.CreateDefault(3, 3);

    public ItemData ItemData => itemData;
    public ToolType ToolType => itemData != null ? itemData.ToolType : ToolType.None;
    public float StaminaCost => staminaCost;
    public int CreatureDamage => creatureDamage;
    public int ResourceDamage => resourceDamage;
    public float ActionCooldown => actionCooldown;
    public ToolAreaMatrix AreaMatrix => areaMatrix;

    public void GetTargetCells(Vector3Int originCell, Vector2 facingDirection, List<Vector3Int> results)
    {
        areaMatrix.GetTargetCells(originCell, facingDirection, results);
    }

    public bool IsSingleCenterTile()
    {
        return areaMatrix.IsSingleCenterTile();
    }

    public void Validate()
    {
        staminaCost = Mathf.Max(0f, staminaCost);
        creatureDamage = Mathf.Max(0, creatureDamage);
        resourceDamage = Mathf.Max(0, resourceDamage);
        actionCooldown = Mathf.Max(0f, actionCooldown);
        areaMatrix.Normalize();
    }
}

/// <summary>
/// Centralized database holding configuration for all farming and gathering tools in a single asset.
/// Place an asset named "ToolConfigDatabase" inside a Resources folder for automatic lookup,
/// or assign it directly on FarmInputController.
/// </summary>
[CreateAssetMenu(fileName = "ToolConfigDatabase", menuName = "Farming/Tool Config Database")]
public class ToolConfigDatabase : ScriptableObject
{
    private static ToolConfigDatabase _instance;

    public static ToolConfigDatabase Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = Resources.Load<ToolConfigDatabase>("ToolConfigDatabase");
            }
            return _instance;
        }
    }

    [Header("Database Classification")]
    [Tooltip("Tag used to classify and quickly match this database (e.g. Hoe, Axe, Pickaxe, Sickle, WateringCan).")]
    [SerializeField] private string configTag;

    [Header("Post-Click Ripple Effect")]
    [Tooltip("Expansion pattern shared by all tools in this database.")]
    [SerializeField] private RipplePatternMode ripplePattern = RipplePatternMode.RadialExpand;

    [Tooltip("Angular sweep direction when Ripple Pattern is SpiralSweep.")]
    [SerializeField] private SweepDirection spiralDirection = SweepDirection.CounterClockwise;

    [Tooltip("List of all configured tools in this database.")]
    [SerializeField] private List<ToolConfigEntry> tools = new List<ToolConfigEntry>();

    private Dictionary<ItemData, ToolConfigEntry> _byItem;
    private Dictionary<string, ToolConfigEntry> _byItemId;

    public string ConfigTag => configTag;
    public RipplePatternMode RipplePattern => ripplePattern;
    public SweepDirection SpiralDirection => spiralDirection;
    public IReadOnlyList<ToolConfigEntry> Tools => tools;

    private void OnEnable()
    {
        if (_instance == null)
        {
            _instance = this;
        }
        RebuildLookup();
    }

    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(configTag))
        {
            configTag = name;
        }

        if (tools != null)
        {
            for (int i = 0; i < tools.Count; i++)
            {
                tools[i]?.Validate();
            }
        }
        RebuildLookup();
    }

    public void RebuildLookup()
    {
        _byItem = new Dictionary<ItemData, ToolConfigEntry>();
        _byItemId = new Dictionary<string, ToolConfigEntry>(StringComparer.OrdinalIgnoreCase);

        if (tools == null) return;

        for (int i = 0; i < tools.Count; i++)
        {
            ToolConfigEntry entry = tools[i];
            if (entry == null || entry.ItemData == null) continue;

            if (!_byItem.ContainsKey(entry.ItemData))
            {
                _byItem[entry.ItemData] = entry;
            }

            if (!string.IsNullOrWhiteSpace(entry.ItemData.ItemID) &&
                !_byItemId.ContainsKey(entry.ItemData.ItemID))
            {
                _byItemId[entry.ItemData.ItemID] = entry;
            }
        }
    }

    public bool TryGetConfig(ItemData item, out ToolConfigEntry config)
    {
        if (item == null)
        {
            config = null;
            return false;
        }

        if (_byItem == null)
        {
            RebuildLookup();
        }

        if (_byItem.TryGetValue(item, out config))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(item.ItemID) &&
            _byItemId.TryGetValue(item.ItemID, out config))
        {
            return true;
        }

        config = null;
        return false;
    }

    public bool TryGetConfig(string itemId, out ToolConfigEntry config)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            config = null;
            return false;
        }

        if (_byItemId == null)
        {
            RebuildLookup();
        }

        return _byItemId.TryGetValue(itemId, out config);
    }
}
