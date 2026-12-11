using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class CharacterStatsModifierTests
{
    private GameObject testObject;
    private CharacterStats stats;

    [SetUp]
    public void SetUp()
    {
        testObject = new GameObject("TestCharacterStats");
        stats = testObject.AddComponent<CharacterStats>();
        stats.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        if (testObject != null)
        {
            Object.DestroyImmediate(testObject);
        }
    }

    [Test]
    public void STAT05_RemoveBySource_OnlyRemovesTargetSource()
    {
        stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"));
        stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 10f, "Skill.Mining"));

        Assert.AreEqual(130f, stats.GetValue(StatType.MaxHealth), 0.001f);

        stats.RemoveModifiersBySource("Equipment.Ring1");
        Assert.AreEqual(110f, stats.GetValue(StatType.MaxHealth), 0.001f);
    }

    [Test]
    public void STAT06_EquipAndUnequip100Times_NoDoubleCounting()
    {
        List<StatModifier> ringMods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 15f, "Equipment.Ring1"),
            new StatModifier(StatType.AttackSpeed, StatModifierType.PercentAdd, 0.10f, "Equipment.Ring1")
        };

        for (int i = 0; i < 100; i++)
        {
            stats.ReplaceModifiersBySource("Equipment.Ring1", ringMods);
            Assert.AreEqual(115f, stats.GetValue(StatType.MaxHealth), 0.001f);
            Assert.AreEqual(1.10f, stats.GetValue(StatType.AttackSpeed), 0.001f);

            stats.RemoveModifiersBySource("Equipment.Ring1");
            Assert.AreEqual(100f, stats.GetValue(StatType.MaxHealth), 0.001f);
            Assert.AreEqual(1.00f, stats.GetValue(StatType.AttackSpeed), 0.001f);
        }
    }

    [Test]
    public void STAT07_TwoIdenticalRings_HaveIndependentSourceIds()
    {
        stats.ReplaceModifiersBySource("Equipment.Ring1", new[]
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 15f, "Equipment.Ring1")
        });
        stats.ReplaceModifiersBySource("Equipment.Ring2", new[]
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 15f, "Equipment.Ring2")
        });

        Assert.AreEqual(130f, stats.GetValue(StatType.MaxHealth), 0.001f);

        stats.RemoveModifiersBySource("Equipment.Ring1");
        Assert.AreEqual(115f, stats.GetValue(StatType.MaxHealth), 0.001f);

        stats.RemoveModifiersBySource("Equipment.Ring2");
        Assert.AreEqual(100f, stats.GetValue(StatType.MaxHealth), 0.001f);
    }

    [Test]
    public void STAT21_AddModifier_RejectsNaNAndInfinity()
    {
        Assert.IsFalse(stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.NaN, "Bad.NaN")));
        Assert.IsFalse(stats.AddModifier(new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.PositiveInfinity, "Bad.Inf")));
        Assert.IsFalse(stats.AddModifier(null));
        Assert.AreEqual(100f, stats.GetValue(StatType.MaxHealth), 0.001f);
    }

    [Test]
    public void STAT22_BatchUpdate_EmitsConsistentStateAcrossAllStats()
    {
        int batchCount = 0;
        bool observedConsistentState = true;

        stats.OnStatChanged += (statType, oldVal, newVal) =>
        {
            // Khi bất kỳ stat nào phát event trong batch, cả 3 stat phải đã ở trạng thái cuối cùng nhất quán
            if (!Mathf.Approximately(stats.GetValue(StatType.MaxHealth), 120f) ||
                !Mathf.Approximately(stats.GetValue(StatType.AttackBonus), 5f) ||
                !Mathf.Approximately(stats.GetValue(StatType.CriticalChanceBonus), 0.05f))
            {
                observedConsistentState = false;
            }
        };

        stats.OnStatsBatchChanged += () => batchCount++;

        stats.ReplaceModifiersBySource("Equipment.Ring1", new[]
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"),
            new StatModifier(StatType.AttackBonus, StatModifierType.Flat, 5f, "Equipment.Ring1"),
            new StatModifier(StatType.CriticalChanceBonus, StatModifierType.Flat, 0.05f, "Equipment.Ring1")
        });

        Assert.IsTrue(observedConsistentState);
        Assert.AreEqual(1, batchCount);
    }
}
