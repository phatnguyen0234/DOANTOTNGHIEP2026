using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Công cụ Editor P5 – Báo cáo cân bằng hầm mỏ 120 tầng (không cần Play Mode).
// Đọc dữ liệu thật (MineFloorDatabase, MineEnemyData, WeaponData, EquipmentData, MiningToolData) và tính theo
// đúng công thức runtime:
//   - Máu quái = Round(maxHp × enemyHpMultiplier) (MineEnemy.MaxHp); số nhát giết = ⌈máu / sát thương kiếm⌉
//   - Sát thương nhận = CalculateMitigatedDamage(Round(attack × enemyDamageMultiplier), Defense) (PlayerHealth)
//   - Số nhát đào = ⌈độ bền / sức đào cuốc⌉; độ bền quặng = Max(độ bền tầng, maxHits prefab) (MineMapGenerator)
// với bộ trang bị KỲ VỌNG theo từng chặng tầng (bảng Loadouts bên dưới). Bỏ qua chí mạng, AttackBonus, kỹ năng
// nên kết quả là kịch bản "trang bị vừa đủ". Ghi CSV ra <project>/BalanceReports/MineBalance.csv và log cảnh báo.
public static class MineBalanceReport
{
    private const string FloorDatabasePath = "Assets/Data/Mining/MineFloorDatabase.asset";
    private const string BaseStatsPath = "Assets/Data/Character/Stats/PlayerBaseStats.asset";
    private const string WeaponFolder = "Assets/Data/Combat/Weapons";
    private const string EquipmentFolder = "Assets/Data/Character/Equipment";
    private const string ToolFolder = "Assets/Data/Mining/Tools";

    // Ngưỡng cảnh báo
    private const int MaxHitsToKill = 7;
    private const int MinHitsToDie = 5;
    private const int MaxSwingsPerOre = 3;
    private const float MaxStaminaShare = 0.6f;

    // Trang bị kỳ vọng theo chặng: (từ tầng, kiếm, bộ giáp, cuốc) — tên vật liệu trong tên asset
    private static readonly (int fromFloor, string sword, string armor, string pickaxe)[] Loadouts =
    {
        (1, "Copper", "Copper", "Copper"),
        (31, "Iron", "Iron", "Copper"),      // không có cuốc Sắt; quặng Sắt xuất hiện từ tầng 31
        (51, "Frost", "Frost", "Frost"),     // Frost Ore từ tinh thể băng (Ice 41+)
        (91, "Frost", "Crimson", "Crimson"), // Crimson Ore từ node Ruby (Lava 81+); kiếm Crimson (55) yếu hơn Frost (64)
        (101, "Obsidian", "Obsidian", "Obsidian")
    };

    private struct Loadout
    {
        public string Label;
        public int SwordDamage;
        public float Defense;
        public float MaxHp;
        public int PickaxePower;
        public float StaminaCost;
    }

    [MenuItem("Tools/Mining/Balance Report (P5)")]
    public static void Run()
    {
        MineFloorDatabase db = AssetDatabase.LoadAssetAtPath<MineFloorDatabase>(FloorDatabasePath);
        if (db == null)
        {
            Debug.LogError($"[MineBalanceReport] Không tìm thấy '{FloorDatabasePath}'.");
            return;
        }

        float baseHp = ReadBaseStat(StatType.MaxHealth, 100f);
        float baseStamina = ReadBaseStat(StatType.MaxStamina, 270f);

        Dictionary<int, Loadout> loadoutCache = new Dictionary<int, Loadout>();
        List<MineFloorData> floors = new List<MineFloorData>();
        for (int i = 0; i < db.Floors.Count; i++) if (db.Floors[i] != null) floors.Add(db.Floors[i]);
        floors.Sort((a, b) => a.FloorNumber.CompareTo(b.FloorNumber));

        StringBuilder csv = new StringBuilder();
        csv.AppendLine("floor,zone,type,loadout,enemy,enemy_hp,hits_to_kill,damage_taken,hits_to_die,rock_swings,max_ore_swings,stamina_share,flags");

        List<string> warnings = new List<string>();
        Dictionary<MineZone, (int minHtk, int maxHtk, int minHtd, int maxHtd)> zoneSummary =
            new Dictionary<MineZone, (int, int, int, int)>();

        foreach (MineFloorData floor in floors)
        {
            int idx = FindLoadoutIndex(floor.FloorNumber);
            if (!loadoutCache.TryGetValue(idx, out Loadout lo))
            {
                lo = BuildLoadout(Loadouts[idx], baseHp);
                loadoutCache[idx] = lo;
            }

            // Đào: đá thường và quặng cứng nhất trên tầng
            int rockSwings = floor.RockCountRange.y > 0 ? CeilDiv(floor.RockDurability, lo.PickaxePower) : 0;
            int maxOreSwings = 0;
            float avgOreSwings = 0f;
            Rock[] ores = floor.OrePrefabs;
            if (ores != null && ores.Length > 0 && floor.OreCountRange.y > 0)
            {
                for (int i = 0; i < ores.Length; i++)
                {
                    if (ores[i] == null) continue;
                    int swings = CeilDiv(Mathf.Max(floor.OreDurability, ores[i].MaxHits), lo.PickaxePower);
                    maxOreSwings = Mathf.Max(maxOreSwings, swings);
                    avgOreSwings += swings;
                }
                avgOreSwings /= ores.Length;
            }

            // Thể lực cho một tầng: phá đủ số đá mở lối xuống + đào trung bình số quặng
            float avgOres = (floor.OreCountRange.x + floor.OreCountRange.y) * 0.5f;
            float rocksNeeded = floor.FloorType == MineFloorType.Safe ? 0 : floor.GuaranteedExitAfterRocksBroken;
            float staminaShare = baseStamina > 0f
                ? (rocksNeeded * rockSwings + avgOres * avgOreSwings) * lo.StaminaCost / baseStamina
                : 0f;

            string floorFlags = "";
            if (maxOreSwings > MaxSwingsPerOre) floorFlags += "ORE_SLOW ";
            if (staminaShare > MaxStaminaShare) floorFlags += "STAMINA ";
            if (floorFlags.Length > 0) warnings.Add($"Tầng {floor.FloorNumber} ({lo.Label}): {floorFlags.Trim()} (quặng {maxOreSwings} nhát, thể lực {staminaShare:P0}/tầng)");

            // Quái: mỗi loại khác nhau trong danh sách sinh của tầng
            HashSet<MineEnemyData> seen = new HashSet<MineEnemyData>();
            bool anyEnemy = false;
            GameObject[] prefabs = floor.EnemyCountRange.y > 0 ? floor.EnemyPrefabs : null;
            if (prefabs != null)
            {
                for (int i = 0; i < prefabs.Length; i++)
                {
                    MineEnemy enemy = prefabs[i] != null ? prefabs[i].GetComponent<MineEnemy>() : null;
                    MineEnemyData data = enemy != null ? enemy.Data : null;
                    if (data == null || !seen.Add(data)) continue;
                    anyEnemy = true;

                    int enemyHp = Mathf.Max(1, Mathf.RoundToInt(data.MaxHp * floor.EnemyHpMultiplier));
                    int htk = CeilDiv(enemyHp, Mathf.Max(1, lo.SwordDamage));
                    int rawHit = Mathf.Max(1, Mathf.RoundToInt(data.AttackDamage * floor.EnemyDamageMultiplier));
                    int taken = StatCalculator.CalculateMitigatedDamage(rawHit, lo.Defense);
                    int htd = CeilDiv(Mathf.RoundToInt(lo.MaxHp), Mathf.Max(1, taken));

                    string flags = floorFlags;
                    if (htk > MaxHitsToKill) flags += "TANKY ";
                    if (htd < MinHitsToDie) flags += "DEADLY ";
                    if (htk > MaxHitsToKill || htd < MinHitsToDie)
                    {
                        warnings.Add($"Tầng {floor.FloorNumber} ({lo.Label}) {data.DisplayName}: {htk} nhát giết, chịu {htd} đòn");
                    }

                    csv.AppendLine(string.Join(",",
                        floor.FloorNumber, floor.Zone, floor.FloorType, lo.Label, Escape(data.DisplayName),
                        enemyHp, htk, taken, htd, rockSwings, maxOreSwings,
                        staminaShare.ToString("0.00", CultureInfo.InvariantCulture), flags.Trim()));

                    zoneSummary.TryGetValue(floor.Zone, out var s);
                    zoneSummary[floor.Zone] = s.maxHtk == 0
                        ? (htk, htk, htd, htd)
                        : (Mathf.Min(s.minHtk, htk), Mathf.Max(s.maxHtk, htk), Mathf.Min(s.minHtd, htd), Mathf.Max(s.maxHtd, htd));
                }
            }

            if (!anyEnemy)
            {
                csv.AppendLine(string.Join(",",
                    floor.FloorNumber, floor.Zone, floor.FloorType, lo.Label, "-", "", "", "", "", rockSwings, maxOreSwings,
                    staminaShare.ToString("0.00", CultureInfo.InvariantCulture), floorFlags.Trim()));
            }
        }

        string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "BalanceReports");
        Directory.CreateDirectory(folder);
        string csvPath = Path.Combine(folder, "MineBalance.csv");
        File.WriteAllText(csvPath, csv.ToString(), new UTF8Encoding(true));

        StringBuilder summary = new StringBuilder("[MineBalanceReport] Tóm tắt theo khu (nhát giết quái / số đòn chịu được):");
        foreach (var kv in zoneSummary)
        {
            summary.Append($"\n  {kv.Key}: giết {kv.Value.minHtk}–{kv.Value.maxHtk} nhát, chịu {kv.Value.minHtd}–{kv.Value.maxHtd} đòn");
        }
        summary.Append($"\n  CSV: {csvPath}");
        Debug.Log(summary.ToString());

        if (warnings.Count == 0)
        {
            Debug.Log($"<color=green>[MineBalanceReport]</color> Không có cảnh báo (ngưỡng: giết ≤ {MaxHitsToKill} nhát, chịu ≥ {MinHitsToDie} đòn, quặng ≤ {MaxSwingsPerOre} nhát, thể lực ≤ {MaxStaminaShare:P0}/tầng).");
        }
        else
        {
            Debug.LogWarning($"[MineBalanceReport] {warnings.Count} cảnh báo:\n" + string.Join("\n", warnings));
        }
    }

    private static int FindLoadoutIndex(int floorNumber)
    {
        int best = 0;
        for (int i = 0; i < Loadouts.Length; i++)
        {
            if (Loadouts[i].fromFloor <= floorNumber) best = i;
        }
        return best;
    }

    private static Loadout BuildLoadout((int fromFloor, string sword, string armor, string pickaxe) spec, float baseHp)
    {
        Loadout lo = new Loadout
        {
            Label = $"{spec.sword} sword / {spec.armor} armor / {spec.pickaxe} pickaxe",
            SwordDamage = 5,
            Defense = 0f,
            MaxHp = baseHp,
            PickaxePower = 1,
            StaminaCost = 4f
        };

        WeaponData weapon = AssetDatabase.LoadAssetAtPath<WeaponData>($"{WeaponFolder}/WeaponData_{spec.sword}Sword.asset");
        if (weapon != null) lo.SwordDamage = weapon.Damage;
        else Debug.LogWarning($"[MineBalanceReport] Thiếu WeaponData_{spec.sword}Sword.");

        foreach ((string slot, string piece) in new[] { ("Head", "Helmet"), ("Body", "Chestplate"), ("Boots", "Boots") })
        {
            EquipmentData eq = AssetDatabase.LoadAssetAtPath<EquipmentData>($"{EquipmentFolder}/{slot}/EquipmentData_{spec.armor}{piece}.asset");
            if (eq == null)
            {
                Debug.LogWarning($"[MineBalanceReport] Thiếu EquipmentData_{spec.armor}{piece}.");
                continue;
            }

            foreach (StatModifierData mod in eq.Modifiers)
            {
                if (mod == null || mod.modifierType != StatModifierType.Flat) continue;
                if (mod.statType == StatType.Defense) lo.Defense += mod.value;
                else if (mod.statType == StatType.MaxHealth) lo.MaxHp += mod.value;
            }
        }

        MiningToolData tool = AssetDatabase.LoadAssetAtPath<MiningToolData>($"{ToolFolder}/MiningToolData_{spec.pickaxe}Pickaxe.asset");
        if (tool != null)
        {
            lo.PickaxePower = tool.MiningPower;
            lo.StaminaCost = tool.StaminaCost;
        }
        else Debug.LogWarning($"[MineBalanceReport] Thiếu MiningToolData_{spec.pickaxe}Pickaxe.");

        return lo;
    }

    // Đọc chỉ số gốc từ PlayerBaseStats (danh sách baseStats: statType + value)
    private static float ReadBaseStat(StatType type, float fallback)
    {
        ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(BaseStatsPath);
        if (asset == null) return fallback;

        SerializedObject so = new SerializedObject(asset);
        SerializedProperty list = so.FindProperty("baseStats");
        if (list == null || !list.isArray) return fallback;

        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty elem = list.GetArrayElementAtIndex(i);
            SerializedProperty t = elem.FindPropertyRelative("statType");
            SerializedProperty v = elem.FindPropertyRelative("value");
            if (t != null && v != null && t.intValue == (int)type) return v.floatValue;
        }
        return fallback;
    }

    private static int CeilDiv(int a, int b)
    {
        if (a <= 0) return 0;
        return (a + Mathf.Max(1, b) - 1) / Mathf.Max(1, b);
    }

    private static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Contains(",") ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }
}
