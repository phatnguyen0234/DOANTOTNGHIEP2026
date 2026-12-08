using System;
using System.Collections.Generic;
using UnityEngine;

// Thành phần trung tâm quản lý toàn bộ chỉ số runtime của nhân vật (gắn trên Player DontDestroyOnLoad).
// Chỉ chịu trách nhiệm lưu Base Stats, Modifier theo nguồn và tính Final Stats; không chứa logic chiến đấu/đào/di chuyển.
public class CharacterStats : MonoBehaviour, IReadOnlyStats
{
    public static CharacterStats Instance { get; private set; }

    [Header("Configuration Assets (Read-Only)")]
    [SerializeField] private StatDatabase statDatabase;
    [SerializeField] private CharacterBaseStatsData baseStatsData;

    public StatDatabase Database => statDatabase;
    public CharacterBaseStatsData BaseStatsData => baseStatsData;
    public bool IsInitialized => isInitialized;

    public event Action<StatType, float, float> OnStatChanged;
    public event Action OnStatsBatchChanged;

    private readonly Dictionary<StatType, float> baseValues = new Dictionary<StatType, float>();
    private readonly Dictionary<StatType, float> finalValues = new Dictionary<StatType, float>();
    private readonly Dictionary<StatType, List<StatModifier>> modifiersByStat = new Dictionary<StatType, List<StatModifier>>();
    private readonly Dictionary<StatType, StatDefinition> fallbackDefinitions = new Dictionary<StatType, StatDefinition>();

    private readonly HashSet<StatType> dirtyStats = new HashSet<StatType>();
    private readonly List<(StatType statType, float oldValue, float newValue)> pendingChanges = new List<(StatType, float, float)>();

    private bool isInitialized = false;
    private int batchDepth = 0;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(this);
            return;
        }

        EnsureInitialized();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void Configure(StatDatabase database, CharacterBaseStatsData baseStats, bool reinitialize = true)
    {
        statDatabase = database;
        baseStatsData = baseStats;

        if (reinitialize)
        {
            Initialize();
        }
    }

    public void Initialize()
    {
        EnsureFallbackDefinitions();

        baseValues.Clear();
        finalValues.Clear();
        modifiersByStat.Clear();
        dirtyStats.Clear();
        pendingChanges.Clear();

        foreach (StatType statType in Enum.GetValues(typeof(StatType)))
        {
            float baseVal = ResolveInitialBaseValue(statType);
            baseValues[statType] = baseVal;
            modifiersByStat[statType] = new List<StatModifier>();

            GetBounds(statType, out float minVal, out float maxVal);
            finalValues[statType] = StatCalculator.Calculate(baseVal, null, minVal, maxVal);
        }

        isInitialized = true;
    }

    public void EnsureInitialized()
    {
        if (!isInitialized)
        {
            Initialize();
        }
    }

    public float GetBaseValue(StatType statType)
    {
        EnsureInitialized();
        return baseValues.TryGetValue(statType, out float value) ? value : ResolveInitialBaseValue(statType);
    }

    public void SetBaseValue(StatType statType, float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            Debug.LogWarning($"[CharacterStats] Từ chối SetBaseValue không hợp lệ ({value}) cho {statType}.", this);
            return;
        }

        EnsureInitialized();
        baseValues[statType] = value;
        MarkDirtyOrRecalculate(statType);
    }

    public float GetValue(StatType statType)
    {
        EnsureInitialized();
        return finalValues.TryGetValue(statType, out float value) ? value : GetBaseValue(statType);
    }

    public IReadOnlyList<StatModifier> GetModifiers(StatType statType)
    {
        EnsureInitialized();
        if (!modifiersByStat.TryGetValue(statType, out List<StatModifier> list))
        {
            list = new List<StatModifier>();
            modifiersByStat[statType] = list;
        }
        return list;
    }

    public List<StatModifier> GetModifiersBySourcePrefix(string sourcePrefix)
    {
        EnsureInitialized();
        List<StatModifier> results = new List<StatModifier>();
        if (string.IsNullOrEmpty(sourcePrefix)) return results;

        foreach (KeyValuePair<StatType, List<StatModifier>> pair in modifiersByStat)
        {
            List<StatModifier> list = pair.Value;
            for (int i = 0; i < list.Count; i++)
            {
                StatModifier mod = list[i];
                if (mod != null && !string.IsNullOrEmpty(mod.sourceId) && mod.sourceId.StartsWith(sourcePrefix, StringComparison.Ordinal))
                {
                    results.Add(mod);
                }
            }
        }

        return results;
    }

    public bool AddModifier(StatModifier modifier)
    {
        if (modifier == null || !modifier.IsValid())
        {
            Debug.LogWarning("[CharacterStats] Từ chối StatModifier null hoặc chứa NaN/Infinity.", this);
            return false;
        }

        EnsureInitialized();

        if (!modifiersByStat.TryGetValue(modifier.statType, out List<StatModifier> list))
        {
            list = new List<StatModifier>();
            modifiersByStat[modifier.statType] = list;
        }

        list.Add(new StatModifier(modifier.statType, modifier.modifierType, modifier.value, modifier.sourceId));
        MarkDirtyOrRecalculate(modifier.statType);
        return true;
    }

    public int AddModifiers(IEnumerable<StatModifier> modifiers)
    {
        if (modifiers == null) return 0;

        EnsureInitialized();
        int added = 0;
        BeginBatchUpdate();
        try
        {
            foreach (StatModifier mod in modifiers)
            {
                if (AddModifier(mod))
                {
                    added++;
                }
            }
        }
        finally
        {
            EndBatchUpdate();
        }

        return added;
    }

    public int RemoveModifiersBySource(string sourceId)
    {
        if (string.IsNullOrEmpty(sourceId)) return 0;

        EnsureInitialized();
        int removedTotal = 0;

        BeginBatchUpdate();
        try
        {
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in modifiersByStat)
            {
                List<StatModifier> list = pair.Value;
                int removed = list.RemoveAll(m => m != null && string.Equals(m.sourceId, sourceId, StringComparison.Ordinal));
                if (removed > 0)
                {
                    removedTotal += removed;
                    dirtyStats.Add(pair.Key);
                }
            }
        }
        finally
        {
            EndBatchUpdate();
        }

        return removedTotal;
    }

    public int RemoveModifiersBySourcePrefix(string sourcePrefix)
    {
        if (string.IsNullOrEmpty(sourcePrefix)) return 0;

        EnsureInitialized();
        int removedTotal = 0;

        BeginBatchUpdate();
        try
        {
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in modifiersByStat)
            {
                List<StatModifier> list = pair.Value;
                int removed = list.RemoveAll(m => m != null && !string.IsNullOrEmpty(m.sourceId) && m.sourceId.StartsWith(sourcePrefix, StringComparison.Ordinal));
                if (removed > 0)
                {
                    removedTotal += removed;
                    dirtyStats.Add(pair.Key);
                }
            }
        }
        finally
        {
            EndBatchUpdate();
        }

        return removedTotal;
    }

    public void ReplaceModifiersBySource(string sourceId, IEnumerable<StatModifier> newModifiers)
    {
        if (string.IsNullOrEmpty(sourceId))
        {
            Debug.LogWarning("[CharacterStats] ReplaceModifiersBySource cần sourceId hợp lệ.", this);
            return;
        }

        EnsureInitialized();
        BeginBatchUpdate();
        try
        {
            RemoveModifiersBySource(sourceId);

            if (newModifiers != null)
            {
                foreach (StatModifier mod in newModifiers)
                {
                    if (mod == null || !mod.IsValid())
                    {
                        Debug.LogWarning($"[CharacterStats] Bỏ qua Modifier không hợp lệ từ nguồn '{sourceId}'.", this);
                        continue;
                    }

                    AddModifier(new StatModifier(mod.statType, mod.modifierType, mod.value, sourceId));
                }
            }
        }
        finally
        {
            EndBatchUpdate();
        }
    }

    public void ClearAllModifiers()
    {
        EnsureInitialized();
        BeginBatchUpdate();
        try
        {
            foreach (KeyValuePair<StatType, List<StatModifier>> pair in modifiersByStat)
            {
                if (pair.Value.Count > 0)
                {
                    pair.Value.Clear();
                    dirtyStats.Add(pair.Key);
                }
            }
        }
        finally
        {
            EndBatchUpdate();
        }
    }

    public void BeginBatchUpdate()
    {
        EnsureInitialized();
        batchDepth++;
    }

    public void EndBatchUpdate()
    {
        if (batchDepth <= 0)
        {
            batchDepth = 0;
            return;
        }

        batchDepth--;
        if (batchDepth > 0) return;

        FlushDirtyStats();
    }

    public void RecalculateStat(StatType statType)
    {
        EnsureInitialized();
        if (batchDepth > 0)
        {
            dirtyStats.Add(statType);
            return;
        }

        dirtyStats.Add(statType);
        FlushDirtyStats();
    }

    public void RecalculateAll()
    {
        EnsureInitialized();
        foreach (StatType statType in Enum.GetValues(typeof(StatType)))
        {
            dirtyStats.Add(statType);
        }

        if (batchDepth == 0)
        {
            FlushDirtyStats();
        }
    }

    public StatBreakdown GetStatBreakdown(StatType statType)
    {
        EnsureInitialized();

        float baseVal = GetBaseValue(statType);
        float finalVal = GetValue(statType);
        List<StatSourceContribution> contributions = new List<StatSourceContribution>();

        if (modifiersByStat.TryGetValue(statType, out List<StatModifier> list))
        {
            for (int i = 0; i < list.Count; i++)
            {
                StatModifier mod = list[i];
                if (mod == null || !mod.IsValid()) continue;

                StatSourceGroup group = StatSourceContribution.ResolveGroup(mod.sourceId);
                contributions.Add(new StatSourceContribution(group, mod.sourceId, mod.modifierType, mod.value));
            }
        }

        return new StatBreakdown(statType, baseVal, finalVal, contributions);
    }

    public StatDefinition GetDefinition(StatType statType)
    {
        if (statDatabase != null && statDatabase.TryGetDefinition(statType, out StatDefinition def))
        {
            return def;
        }

        EnsureFallbackDefinitions();
        return fallbackDefinitions.TryGetValue(statType, out StatDefinition fallback) ? fallback : null;
    }

    private void MarkDirtyOrRecalculate(StatType statType)
    {
        dirtyStats.Add(statType);
        if (batchDepth == 0)
        {
            FlushDirtyStats();
        }
    }

    // Tính lại toàn bộ chỉ số dirty vào finalValues TRƯỚC khi phát bất kỳ event nào để UI/Controller luôn đọc trạng thái nhất quán (STAT-22).
    private void FlushDirtyStats()
    {
        if (dirtyStats.Count == 0) return;

        pendingChanges.Clear();

        foreach (StatType statType in dirtyStats)
        {
            float oldValue = finalValues.TryGetValue(statType, out float cached) ? cached : GetBaseValue(statType);
            float baseValue = GetBaseValue(statType);
            modifiersByStat.TryGetValue(statType, out List<StatModifier> list);
            GetBounds(statType, out float minVal, out float maxVal);

            float newValue = StatCalculator.Calculate(baseValue, list, minVal, maxVal);
            finalValues[statType] = newValue;

            if (!Mathf.Approximately(oldValue, newValue))
            {
                pendingChanges.Add((statType, oldValue, newValue));
            }
        }

        dirtyStats.Clear();

        if (pendingChanges.Count == 0) return;

        for (int i = 0; i < pendingChanges.Count; i++)
        {
            var change = pendingChanges[i];
            OnStatChanged?.Invoke(change.statType, change.oldValue, change.newValue);
        }

        OnStatsBatchChanged?.Invoke();
        pendingChanges.Clear();
    }

    private float ResolveInitialBaseValue(StatType statType)
    {
        if (baseStatsData != null && baseStatsData.TryGetBaseValue(statType, out float baseVal))
        {
            return baseVal;
        }

        if (statDatabase != null && statDatabase.TryGetDefinition(statType, out StatDefinition dbDef))
        {
            return dbDef.defaultValue;
        }

        EnsureFallbackDefinitions();
        return fallbackDefinitions.TryGetValue(statType, out StatDefinition fallback) ? fallback.defaultValue : 0f;
    }

    private void GetBounds(StatType statType, out float minValue, out float maxValue)
    {
        StatDefinition def = GetDefinition(statType);
        if (def != null)
        {
            minValue = def.minValue;
            maxValue = def.maxValue;
            return;
        }

        minValue = float.MinValue;
        maxValue = float.MaxValue;
    }

    private void EnsureFallbackDefinitions()
    {
        if (fallbackDefinitions.Count > 0) return;

        List<StatDefinition> defaults = StatDatabase.CreateDefaultDefinitions();
        for (int i = 0; i < defaults.Count; i++)
        {
            StatDefinition def = defaults[i];
            if (def != null && !fallbackDefinitions.ContainsKey(def.statType))
            {
                fallbackDefinitions.Add(def.statType, def);
            }
        }
    }
}
