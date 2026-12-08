using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

// Bộ kiểm thử tích hợp tổng hợp toàn bộ 20 ca bắt buộc (STAT-01..07, STAT-10..22 — không gồm Buff STAT-08/09)
// chạy trực tiếp trong Unity Editor mà không cần chỉnh sửa cấu trúc Assembly-CSharp.
public static class CharacterStatsVerificationRunner
{
    [MenuItem("Tools/Character Stats/Run Verification Suite (STAT-01..22)")]
    public static void RunAllChecks()
    {
        int passed = 0;
        int failed = 0;
        StringBuilder report = new StringBuilder();
        report.AppendLine("=== CHARACTER STATS VERIFICATION SUITE (20 TESTS) ===");

        RunTest("STAT-01 Base Stats Init", Test_STAT01_BaseStats, ref passed, ref failed, report);
        RunTest("STAT-02 Flat +20 HP", Test_STAT02_FlatModifier, ref passed, ref failed, report);
        RunTest("STAT-03 PercentAdd +10% HP", Test_STAT03_PercentAdd, ref passed, ref failed, report);
        RunTest("STAT-04 Combined Modifiers & Clamp", Test_STAT04_CombinedOrder, ref passed, ref failed, report);
        RunTest("STAT-05 Remove By Source", Test_STAT05_RemoveBySource, ref passed, ref failed, report);
        RunTest("STAT-06 Equip/Unequip 100 Times", Test_STAT06_Equip100Times, ref passed, ref failed, report);
        RunTest("STAT-07 Two Identical Rings Independent", Test_STAT07_TwoIdenticalRings, ref passed, ref failed, report);
        RunTest("STAT-10 MaxHealth Decrease Clamps CurrentHp", Test_STAT10_ClampCurrentHp, ref passed, ref failed, report);
        RunTest("STAT-11 MaxHealth Toggle No Free Heal", Test_STAT11_NoFreeHeal, ref passed, ref failed, report);
        RunTest("STAT-14 Weapon Swap CombatStatResolver", Test_STAT14_WeaponSwap, ref passed, ref failed, report);
        RunTest("STAT-15 Pickaxe Swap MiningStatResolver", Test_STAT15_PickaxeSwap, ref passed, ref failed, report);
        RunTest("PHASE3 Combat Formulas (ATK, Speed, CritMult)", Test_PHASE3_CombatFormulas, ref passed, ref failed, report);
        RunTest("PHASE3 Mining Formulas (Cooldown, Hits, Speed)", Test_PHASE3_MiningFormulas, ref passed, ref failed, report);
        RunTest("PHASE3 DropGenerator Decimal Luck & YieldBonus Filter", Test_PHASE3_DropLuckAndYield, ref passed, ref failed, report);
        RunTest("STAT-16 High Defense Cap 75% & Min 1 Dmg", Test_STAT16_DefenseCap, ref passed, ref failed, report);
        RunTest("STAT-17 Crit Chance Clamp 50% & Non-Negative", Test_STAT17_CritClamp, ref passed, ref failed, report);
        RunTest("STAT-18 Save & Load No Double Counting", Test_STAT18_SaveLoadReconstruction, ref passed, ref failed, report);
        RunTest("STAT-19 Legacy Save Migration", Test_STAT19_LegacySaveMigration, ref passed, ref failed, report);
        RunTest("STAT-20 Knockout No Auto-Revive On MaxHp Change", Test_STAT20_KnockoutNoAutoRevive, ref passed, ref failed, report);
        RunTest("STAT-21 Reject NaN & Infinity Modifiers", Test_STAT21_RejectNaNInfinity, ref passed, ref failed, report);
        RunTest("STAT-22 Batch Update Consistent UI Snapshot", Test_STAT22_BatchConsistency, ref passed, ref failed, report);

        report.AppendLine($"=== RESULT: {passed} PASSED | {failed} FAILED (STAT-12, STAT-13 kiểm chứng PlayMode chuyển Scene Main <-> Mine) ===");

        if (failed == 0)
        {
            Debug.Log($"<color=#80FF80>{report}</color>");
        }
        else
        {
            Debug.LogError(report.ToString());
        }
    }

    private static void RunTest(string name, Action test, ref int passed, ref int failed, StringBuilder sb)
    {
        try
        {
            test();
            passed++;
            sb.AppendLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            failed++;
            sb.AppendLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void AssertEqual(float expected, float actual, float tol = 0.001f, string msg = "")
    {
        if (Mathf.Abs(expected - actual) > tol)
        {
            throw new Exception($"{msg} Expected={expected}, Actual={actual}");
        }
    }

    private static void AssertTrue(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    private static void Test_STAT01_BaseStats()
    {
        GameObject go = new GameObject("V_STAT01");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            AssertEqual(100f, stats.GetValue(StatType.MaxHealth), 0.001f, "MaxHealth");
            AssertEqual(270f, stats.GetValue(StatType.MaxStamina), 0.001f, "MaxStamina");
            AssertEqual(8f, stats.GetValue(StatType.MoveSpeed), 0.001f, "MoveSpeed");
            AssertEqual(2f, stats.GetValue(StatType.PickupRadius), 0.001f, "PickupRadius");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT02_FlatModifier()
    {
        float res = StatCalculator.Calculate(100f, new[] { new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "T") }, 1f, 1000f);
        AssertEqual(120f, res);
    }

    private static void Test_STAT03_PercentAdd()
    {
        float res = StatCalculator.Calculate(100f, new[] { new StatModifier(StatType.MaxHealth, StatModifierType.PercentAdd, 0.10f, "T") }, 1f, 1000f);
        AssertEqual(110f, res);
    }

    private static void Test_STAT04_CombinedOrder()
    {
        float res = StatCalculator.Calculate(100f, new[]
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "A"),
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentAdd, 0.10f, "B"),
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentMultiply, 0.20f, "C")
        }, 1f, 1000f);
        AssertEqual(158.4f, res);
    }

    private static void Test_STAT05_RemoveBySource()
    {
        GameObject go = new GameObject("V_STAT05");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"));
            stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 10f, "Skill.Combat.Permanent"));
            stats.RemoveModifiersBySource("Equipment.Ring1");
            AssertEqual(110f, stats.GetValue(StatType.MaxHealth));
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT06_Equip100Times()
    {
        GameObject go = new GameObject("V_STAT06");
        ItemData ringItem = ScriptableObject.CreateInstance<ItemData>();
        EquipmentData ringData = ScriptableObject.CreateInstance<EquipmentData>();
        try
        {
            ringData.Configure(ringItem, EquipmentCategory.Ring, new List<StatModifierData>
            {
                new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 20f)
            });
            SetPrivateField(ringItem, "equipmentData", ringData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            EquipmentSystem eq = go.AddComponent<EquipmentSystem>();
            EquipmentStatProvider provider = go.AddComponent<EquipmentStatProvider>();
            provider.Bind(stats, eq);

            for (int i = 0; i < 100; i++)
            {
                AssertTrue(eq.TryEquipDirect(ringItem, EquipmentSlotType.Ring1, out _), "Equip failed");
                AssertEqual(120f, stats.GetValue(StatType.MaxHealth));
                AssertTrue(eq.TryUnequipDirect(EquipmentSlotType.Ring1, out _), "Unequip failed");
                AssertEqual(100f, stats.GetValue(StatType.MaxHealth));
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(ringItem);
            UnityEngine.Object.DestroyImmediate(ringData);
        }
    }

    private static void Test_STAT07_TwoIdenticalRings()
    {
        GameObject go = new GameObject("V_STAT07");
        ItemData ringItem = ScriptableObject.CreateInstance<ItemData>();
        EquipmentData ringData = ScriptableObject.CreateInstance<EquipmentData>();
        try
        {
            ringData.Configure(ringItem, EquipmentCategory.Ring, new List<StatModifierData>
            {
                new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 15f)
            });
            SetPrivateField(ringItem, "equipmentData", ringData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            EquipmentSystem eq = go.AddComponent<EquipmentSystem>();
            EquipmentStatProvider provider = go.AddComponent<EquipmentStatProvider>();
            provider.Bind(stats, eq);

            eq.TryEquipDirect(ringItem, EquipmentSlotType.Ring1, out _);
            eq.TryEquipDirect(ringItem, EquipmentSlotType.Ring2, out _);
            AssertEqual(130f, stats.GetValue(StatType.MaxHealth));

            eq.TryUnequipDirect(EquipmentSlotType.Ring1, out _);
            AssertEqual(115f, stats.GetValue(StatType.MaxHealth));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(ringItem);
            UnityEngine.Object.DestroyImmediate(ringData);
        }
    }

    private static void Test_STAT10_ClampCurrentHp()
    {
        GameObject go = new GameObject("V_STAT10");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            PlayerHealth health = go.AddComponent<PlayerHealth>();
            health.BindCharacterStats(stats);

            stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"));
            health.RestoreHealth(115);
            AssertEqual(115, health.CurrentHp);

            stats.RemoveModifiersBySource("Equipment.Ring1");
            AssertEqual(100, health.MaxHp);
            AssertEqual(100, health.CurrentHp, 0.001f, "CurrentHp must clamp to new MaxHp");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT11_NoFreeHeal()
    {
        GameObject go = new GameObject("V_STAT11");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            PlayerHealth health = go.AddComponent<PlayerHealth>();
            health.BindCharacterStats(stats);
            health.RestoreHealth(60);

            for (int i = 0; i < 10; i++)
            {
                stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"));
                AssertEqual(60, health.CurrentHp, 0.001f, "Must not heal on equip");
                stats.RemoveModifiersBySource("Equipment.Ring1");
                AssertEqual(60, health.CurrentHp, 0.001f, "Must remain 60 on unequip");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT14_WeaponSwap()
    {
        GameObject go = new GameObject("V_STAT14");
        ItemData woodSword = ScriptableObject.CreateInstance<ItemData>();
        ItemData ironSword = ScriptableObject.CreateInstance<ItemData>();
        try
        {
            SetPrivateField(woodSword, "itemID", "wooden_sword");
            SetPrivateField(woodSword, "itemName", "Wooden Sword");
            SetPrivateField(woodSword, "itemType", ItemType.Weapon);
            SetPrivateField(woodSword, "toolType", ToolType.Sword);

            SetPrivateField(ironSword, "itemID", "iron_sword");
            SetPrivateField(ironSword, "itemName", "Iron Sword");
            SetPrivateField(ironSword, "itemType", ItemType.Weapon);
            SetPrivateField(ironSword, "toolType", ToolType.Sword);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.AttackBonus, StatModifierType.Flat, 5f, "Equipment.Ring1"));

            ResolvedAttackProfile p1 = CombatStatResolver.Resolve(woodSword, stats);
            ResolvedAttackProfile p2 = CombatStatResolver.Resolve(ironSword, stats);

            AssertEqual(17, p1.FinalDamage, 0.001f, "Wood(12)+5");
            AssertEqual(30, p2.FinalDamage, 0.001f, "Iron(25)+5");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(woodSword);
            UnityEngine.Object.DestroyImmediate(ironSword);
        }
    }

    private static void Test_STAT15_PickaxeSwap()
    {
        GameObject go = new GameObject("V_STAT15");
        ItemData pickaxe = ScriptableObject.CreateInstance<ItemData>();
        MiningToolData toolData = ScriptableObject.CreateInstance<MiningToolData>();
        try
        {
            toolData.Configure("Iron Pickaxe", pickaxe, 3, 3, 0.4f);
            SetPrivateField(pickaxe, "miningToolData", toolData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.MiningPowerBonus, StatModifierType.Flat, 1f, "Equipment.Ring1"));

            ResolvedMiningProfile profile = MiningStatResolver.Resolve(pickaxe, stats);
            AssertEqual(4, profile.MiningDamage);
            AssertEqual(3, profile.CalculateHitsRequired(9));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(pickaxe);
            UnityEngine.Object.DestroyImmediate(toolData);
        }
    }

    private static void Test_PHASE3_CombatFormulas()
    {
        GameObject go = new GameObject("V_P3_COMBAT");
        ItemData swordItem = ScriptableObject.CreateInstance<ItemData>();
        WeaponData weaponData = ScriptableObject.CreateInstance<WeaponData>();
        try
        {
            SetPrivateField(weaponData, "weaponName", "Wooden Sword");
            SetPrivateField(weaponData, "damage", 12);
            SetPrivateField(weaponData, "attackCooldown", 0.40f);
            SetPrivateField(weaponData, "critChance", 0.05f);
            SetPrivateField(weaponData, "critMultiplier", 1.50f);
            SetPrivateField(weaponData, "animationSpeed", 1.0f);
            SetPrivateField(swordItem, "weaponData", weaponData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.AttackBonus, StatModifierType.Flat, 8f, "Test.Atk"));
            stats.AddModifier(new StatModifier(StatType.DamageMultiplier, StatModifierType.PercentAdd, 0.25f, "Test.Mult"));
            stats.AddModifier(new StatModifier(StatType.AttackSpeed, StatModifierType.PercentAdd, 0.25f, "Test.Spd"));
            stats.AddModifier(new StatModifier(StatType.CriticalChanceBonus, StatModifierType.Flat, 0.10f, "Test.Crit"));
            stats.AddModifier(new StatModifier(StatType.CriticalDamageBonus, StatModifierType.Flat, 0.30f, "Test.CritDmg"));

            ResolvedAttackProfile profile = CombatStatResolver.Resolve(swordItem, stats);

            // (12 + 8) * 1.25 = 25
            AssertEqual(25, profile.FinalDamage, 0.001f, "ATK formula");
            // 0.40 / 1.25 = 0.32s
            AssertEqual(0.32f, profile.Cooldown, 0.001f, "Cooldown formula");
            // 1.0 * 1.25 = 1.25 anim speed
            AssertEqual(1.25f, profile.AnimationSpeed, 0.001f, "AnimSpeed formula");
            // 0.05 + 0.10 = 0.15 crit chance
            AssertEqual(0.15f, profile.CritChance, 0.001f, "CritChance formula");
            // 1.50 + 0.30 = 1.80 crit mult
            AssertEqual(1.80f, profile.CritMultiplier, 0.001f, "CritMultiplier formula");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(swordItem);
            UnityEngine.Object.DestroyImmediate(weaponData);
        }
    }

    private static void Test_PHASE3_MiningFormulas()
    {
        GameObject go = new GameObject("V_P3_MINING");
        ItemData pickaxe = ScriptableObject.CreateInstance<ItemData>();
        MiningToolData toolData = ScriptableObject.CreateInstance<MiningToolData>();
        try
        {
            toolData.Configure("Iron Pickaxe", pickaxe, 3, 3, 0.40f, 4f, 1.85f, 1f);
            SetPrivateField(pickaxe, "miningToolData", toolData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.MiningPowerBonus, StatModifierType.Flat, 1f, "Test.MP"));
            stats.AddModifier(new StatModifier(StatType.MiningSpeed, StatModifierType.PercentAdd, 0.25f, "Test.MS"));
            stats.AddModifier(new StatModifier(StatType.MiningYieldBonus, StatModifierType.Flat, 0.20f, "Test.MY"));
            stats.AddModifier(new StatModifier(StatType.Luck, StatModifierType.Flat, 0.05f, "Test.Luck"));

            ResolvedMiningProfile profile = MiningStatResolver.Resolve(pickaxe, stats);
            AssertEqual(4, profile.MiningDamage, 0.001f, "MiningDamage = 3 + 1");
            AssertEqual(3, profile.CalculateHitsRequired(9), 0.001f, "Ceil(9/4) = 3 hits");
            AssertEqual(0.32f, profile.Cooldown, 0.001f, "0.40 / 1.25 = 0.32s");
            AssertEqual(1.25f, profile.AnimationSpeed, 0.001f, "AnimSpeed 1.25x");
            AssertEqual(0.20f, profile.MiningYieldBonus, 0.001f, "MiningYieldBonus");
            AssertEqual(0.05f, profile.Luck, 0.001f, "Luck");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(pickaxe);
            UnityEngine.Object.DestroyImmediate(toolData);
        }
    }

    private static void Test_PHASE3_DropLuckAndYield()
    {
        DropTable table = ScriptableObject.CreateInstance<DropTable>();
        ItemData commonOre = ScriptableObject.CreateInstance<ItemData>();
        ItemData rareGem = ScriptableObject.CreateInstance<ItemData>();
        try
        {
            // Mục 1: quặng thường (dropChance = 1, affectedByYieldBonus = true)
            DropEntry oreEntry = new DropEntry(commonOre, 2, 2, 1f);
            SetPrivateField(oreEntry, "affectedByYieldBonus", true);

            // Mục 2: đá quý hiếm (dropChance = 0.50, affectedByLuck = true, affectedByYieldBonus = false)
            DropEntry gemEntry = new DropEntry(rareGem, 1, 1, 0.50f);
            SetPrivateField(gemEntry, "affectedByLuck", true);
            SetPrivateField(gemEntry, "affectedByYieldBonus", false);

            SetPrivateField(table, "entries", new List<DropEntry> { oreEntry, gemEntry });

            // Với Luck = 0.50 (+50% thập phân -> 0.50 + 0.50 = 1.00 chắc chắn rơi) và yieldBonus = 1.0 (chắc chắn +1 quặng thường, không +1 đá quý)
            DropContext ctx = new DropContext(null, null, null, 1, 1f, luck: 0.50f, yieldBonusChance: 1.0f);
            List<ItemDropResult> drops = DropGenerator.Generate(table, ctx);

            AssertEqual(2, drops.Count, 0.001f, "Both ore and luck-boosted gem must drop");
            AssertEqual(3, drops[0].amount, 0.001f, "Common ore gets +1 yield bonus (2 -> 3)");
            AssertEqual(1, drops[1].amount, 0.001f, "Rare gem must NOT get yield bonus (stays 1)");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(table);
            UnityEngine.Object.DestroyImmediate(commonOre);
            UnityEngine.Object.DestroyImmediate(rareGem);
        }
    }

    private static void Test_STAT16_DefenseCap()
    {
        AssertEqual(0.75f, StatCalculator.CalculateDefenseReduction(500f));
        AssertEqual(25, StatCalculator.CalculateMitigatedDamage(100, 500f));
        AssertEqual(1, StatCalculator.CalculateMitigatedDamage(1, 500f));
    }

    private static void Test_STAT17_CritClamp()
    {
        GameObject go = new GameObject("V_STAT17");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            stats.AddModifier(new StatModifier(StatType.CriticalChanceBonus, StatModifierType.Flat, 0.80f, "Test.HighCrit"));
            ResolvedAttackProfile p = CombatStatResolver.Resolve((ItemData)null, stats);
            AssertEqual(0.50f, p.CritChance, 0.001f, "Max crit 50%");

            stats.ReplaceModifiersBySource("Test.HighCrit", new[]
            {
                new StatModifier(StatType.CriticalChanceBonus, StatModifierType.Flat, -0.80f, "Test.HighCrit")
            });
            ResolvedAttackProfile pNeg = CombatStatResolver.Resolve((ItemData)null, stats);
            AssertEqual(0f, pNeg.CritChance, 0.001f, "Min crit 0%");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT18_SaveLoadReconstruction()
    {
        GameObject go = new GameObject("V_STAT18");
        ItemData ringItem = ScriptableObject.CreateInstance<ItemData>();
        EquipmentData ringData = ScriptableObject.CreateInstance<EquipmentData>();
        try
        {
            SetPrivateField(ringItem, "itemID", "test_ring_hp");
            ringData.Configure(ringItem, EquipmentCategory.Ring, new List<StatModifierData>
            {
                new StatModifierData(StatType.MaxHealth, StatModifierType.Flat, 50f)
            });
            SetPrivateField(ringItem, "equipmentData", ringData);

            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            PlayerHealth health = go.AddComponent<PlayerHealth>();
            health.BindCharacterStats(stats);
            PlayerStamina stamina = go.AddComponent<PlayerStamina>();
            stamina.BindCharacterStats(stats);
            EquipmentSystem eq = go.AddComponent<EquipmentSystem>();
            EquipmentStatProvider provider = go.AddComponent<EquipmentStatProvider>();
            provider.Bind(stats, eq);

            eq.TryEquipDirect(ringItem, EquipmentSlotType.Ring1, out _);
            health.RestoreHealth(130);
            AssertEqual(150, health.MaxHp);

            CharacterStatsSaveData saved = CharacterStatsSaveHandler.CaptureData(stats, health, stamina, eq);
            string json = JsonUtility.ToJson(saved);
            CharacterStatsSaveData loaded = JsonUtility.FromJson<CharacterStatsSaveData>(json);

            // Restore lặp lại 3 lần để chứng minh không bao giờ cộng đôi thành 200 HP
            for (int i = 0; i < 3; i++)
            {
                CharacterStatsSaveHandler.RestoreData(loaded, null, stats, health, stamina, eq, provider, itemResolver: id => id == "test_ring_hp" ? ringItem : null);
                AssertEqual(150, health.MaxHp, 0.001f, $"Load #{i + 1} MaxHp");
                AssertEqual(130, health.CurrentHp, 0.001f, $"Load #{i + 1} CurrentHp");
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(ringItem);
            UnityEngine.Object.DestroyImmediate(ringData);
        }
    }

    private static void Test_STAT19_LegacySaveMigration()
    {
        GameObject go = new GameObject("V_STAT19");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            PlayerHealth health = go.AddComponent<PlayerHealth>();
            health.BindCharacterStats(stats);
            PlayerStamina stamina = go.AddComponent<PlayerStamina>();
            stamina.BindCharacterStats(stats);
            EquipmentSystem eq = go.AddComponent<EquipmentSystem>();
            EquipmentStatProvider provider = go.AddComponent<EquipmentStatProvider>();
            provider.Bind(stats, eq);

            PlayerData legacy = new PlayerData(Vector3.zero, Vector2.down, 180f, 270f);
            CharacterStatsSaveHandler.RestoreData(null, legacy, stats, health, stamina, eq, provider);

            AssertEqual(100, health.MaxHp);
            AssertEqual(100, health.CurrentHp);
            AssertEqual(270f, stamina.Max);
            AssertEqual(180f, stamina.CurrentStamina);
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT20_KnockoutNoAutoRevive()
    {
        GameObject go = new GameObject("V_STAT20");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            PlayerHealth health = go.AddComponent<PlayerHealth>();
            health.BindCharacterStats(stats);

            health.TakeDamage(new DamageInfo(500, Vector2.down, 0f, null, null, "TestBoss"));
            AssertTrue(health.IsKnockedOut, "Player must be knocked out");
            AssertEqual(0, health.CurrentHp);

            stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 50f, "Equipment.Ring1"));
            AssertTrue(health.IsKnockedOut, "Changing MaxHealth must NOT revive knocked out player");
            AssertEqual(0, health.CurrentHp);
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT21_RejectNaNInfinity()
    {
        GameObject go = new GameObject("V_STAT21");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();
            AssertTrue(!stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.NaN, "Bad")), "NaN rejected");
            AssertTrue(!stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.PositiveInfinity, "Bad")), "Inf rejected");
            AssertEqual(100f, stats.GetValue(StatType.MaxHealth));
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void Test_STAT22_BatchConsistency()
    {
        GameObject go = new GameObject("V_STAT22");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();

            int batchCalls = 0;
            bool consistent = true;
            stats.OnStatChanged += (_, __, ___) =>
            {
                if (!Mathf.Approximately(stats.GetValue(StatType.MaxHealth), 120f) ||
                    !Mathf.Approximately(stats.GetValue(StatType.Defense), 10f))
                {
                    consistent = false;
                }
            };
            stats.OnStatsBatchChanged += () => batchCalls++;

            stats.ReplaceModifiersBySource("Equipment.Body", new[]
            {
                new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Body"),
                new StatModifier(StatType.Defense, StatModifierType.Flat, 10f, "Equipment.Body")
            });

            AssertTrue(consistent, "All stats in batch must already be updated when events fire");
            AssertEqual(1, batchCalls, 0.001f, "Batch event fires once");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (field == null) throw new Exception($"Field '{fieldName}' not found on {target.GetType().Name}");
        field.SetValue(target, value);
    }
}
