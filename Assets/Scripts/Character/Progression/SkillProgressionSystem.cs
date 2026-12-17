using System;
using System.Collections.Generic;
using UnityEngine;

// Hệ thống tiến trình kỹ năng theo từng hoạt động (Farming, Mining, Combat, Fishing, Foraging).
// Cấp độ 0..10; khi lên cấp phát OnSkillLevelChanged để SkillStatProvider cập nhật Modifier vào CharacterStats.
public class SkillProgressionSystem : MonoBehaviour
{
    public const int MaxSkillLevel = 10;

    public static SkillProgressionSystem Instance { get; private set; }

    public event Action<SkillType, int, int> OnSkillExpChanged;
    public event Action<SkillType, int> OnSkillLevelChanged;
    public event Action OnSkillsReloaded;

    // Ngưỡng EXP cần để lên từng cấp (1 -> 10)
    private static readonly int[] ExpThresholds = { 100, 250, 450, 700, 1000, 1400, 1900, 2500, 3200, 4000 };

    private readonly Dictionary<SkillType, int> levels = new Dictionary<SkillType, int>();
    private readonly Dictionary<SkillType, int> currentExps = new Dictionary<SkillType, int>();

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

    public int GetLevel(SkillType skillType)
    {
        EnsureInitialized();
        return levels.TryGetValue(skillType, out int lv) ? lv : 0;
    }

    public int GetExp(SkillType skillType)
    {
        EnsureInitialized();
        return currentExps.TryGetValue(skillType, out int exp) ? exp : 0;
    }

    public int GetExpRequiredForNextLevel(SkillType skillType)
    {
        int lv = GetLevel(skillType);
        if (lv >= MaxSkillLevel) return 0;
        return ExpThresholds[Mathf.Clamp(lv, 0, ExpThresholds.Length - 1)];
    }

    public void AddExp(SkillType skillType, int amount)
    {
        if (amount <= 0) return;
        EnsureInitialized();

        int lv = levels[skillType];
        if (lv >= MaxSkillLevel) return;

        int exp = currentExps[skillType] + amount;
        bool leveledUp = false;

        while (lv < MaxSkillLevel)
        {
            int required = ExpThresholds[Mathf.Clamp(lv, 0, ExpThresholds.Length - 1)];
            if (exp < required) break;

            exp -= required;
            lv++;
            leveledUp = true;
        }

        if (lv >= MaxSkillLevel)
        {
            exp = 0;
        }

        levels[skillType] = lv;
        currentExps[skillType] = exp;

        OnSkillExpChanged?.Invoke(skillType, exp, GetExpRequiredForNextLevel(skillType));
        if (leveledUp)
        {
            OnSkillLevelChanged?.Invoke(skillType, lv);
            // [SFX-HOOK] Play level-up chime only on genuine skill level increase.
            SFXManager.Instance?.PlayLocal(SFXId.LevelUp);
        }
    }

    public void SetLevel(SkillType skillType, int level)
    {
        EnsureInitialized();
        int clamped = Mathf.Clamp(level, 0, MaxSkillLevel);
        if (levels[skillType] == clamped) return;

        levels[skillType] = clamped;
        currentExps[skillType] = 0;
        OnSkillLevelChanged?.Invoke(skillType, clamped);
    }

    public List<SkillProgressSaveData> CaptureSaveData()
    {
        EnsureInitialized();
        List<SkillProgressSaveData> list = new List<SkillProgressSaveData>();
        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            list.Add(new SkillProgressSaveData((int)skill, levels[skill], currentExps[skill]));
        }
        return list;
    }

    public void RestoreSaveData(IReadOnlyList<SkillProgressSaveData> saved)
    {
        EnsureInitialized();
        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            levels[skill] = 0;
            currentExps[skill] = 0;
        }

        if (saved != null)
        {
            for (int i = 0; i < saved.Count; i++)
            {
                SkillProgressSaveData entry = saved[i];
                if (entry == null || !Enum.IsDefined(typeof(SkillType), entry.skillType)) continue;

                SkillType skill = (SkillType)entry.skillType;
                levels[skill] = Mathf.Clamp(entry.level, 0, MaxSkillLevel);
                currentExps[skill] = Mathf.Max(0, entry.currentExp);
            }
        }

        OnSkillsReloaded?.Invoke();
    }

    private void EnsureInitialized()
    {
        foreach (SkillType skill in Enum.GetValues(typeof(SkillType)))
        {
            if (!levels.ContainsKey(skill)) levels[skill] = 0;
            if (!currentExps.ContainsKey(skill)) currentExps[skill] = 0;
        }
    }
}
