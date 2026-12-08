using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class StatCalculatorTests
{
    [Test]
    public void STAT01_BaseValues_MatchDefaultProjectConfig()
    {
        GameObject go = new GameObject("TestPlayerStats");
        try
        {
            CharacterStats stats = go.AddComponent<CharacterStats>();
            stats.Initialize();

            Assert.AreEqual(100f, stats.GetValue(StatType.MaxHealth), 0.001f);
            Assert.AreEqual(270f, stats.GetValue(StatType.MaxStamina), 0.001f);
            Assert.AreEqual(8f, stats.GetValue(StatType.MoveSpeed), 0.001f);
            Assert.AreEqual(2f, stats.GetValue(StatType.PickupRadius), 0.001f);
            Assert.AreEqual(1f, stats.GetValue(StatType.AttackSpeed), 0.001f);
            Assert.AreEqual(0f, stats.GetValue(StatType.Luck), 0.001f);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void STAT02_FlatModifier_AddsDirectlyToBase()
    {
        List<StatModifier> mods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1")
        };

        float result = StatCalculator.Calculate(100f, mods, 1f, 1000f);
        Assert.AreEqual(120f, result, 0.001f);
    }

    [Test]
    public void STAT03_PercentAddModifier_AppliesFormulaCorrectly()
    {
        List<StatModifier> mods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentAdd, 0.10f, "Skill.Combat")
        };

        float result = StatCalculator.Calculate(100f, mods, 1f, 1000f);
        Assert.AreEqual(110f, result, 0.001f);
    }

    [Test]
    public void STAT04_CombinedModifiers_FollowExactOrderAndClamp()
    {
        // (100 + 20) * (1 + 0.10) * (1 + 0.20) = 158.4
        List<StatModifier> mods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentMultiply, 0.20f, "Skill.Bonus"),
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 20f, "Equipment.Ring1"),
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentAdd, 0.10f, "Equipment.Body")
        };

        float result = StatCalculator.Calculate(100f, mods, 1f, 1000f);
        Assert.AreEqual(158.4f, result, 0.001f);

        // Kiểm tra Clamp Max
        float clampedMax = StatCalculator.Calculate(100f, mods, 1f, 150f);
        Assert.AreEqual(150f, clampedMax, 0.001f);

        // Kiểm tra Clamp Min
        List<StatModifier> negativeMods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, -500f, "Test.Neg")
        };
        float clampedMin = StatCalculator.Calculate(100f, negativeMods, 1f, 1000f);
        Assert.AreEqual(1f, clampedMin, 0.001f);
    }

    [Test]
    public void STAT16_DefenseFormula_DiminishingReturnsCapAt75PercentAndMin1Damage()
    {
        // Defense 25 -> 25 / 75 = 33.33% reduction; 30 * (2/3) = 20
        Assert.AreEqual(1f / 3f, StatCalculator.CalculateDefenseReduction(25f), 0.001f);
        Assert.AreEqual(20, StatCalculator.CalculateMitigatedDamage(30, 25f));

        // Defense rất cao (500) -> bị giới hạn tối đa 75% reduction
        Assert.AreEqual(0.75f, StatCalculator.CalculateDefenseReduction(500f), 0.001f);
        Assert.AreEqual(25, StatCalculator.CalculateMitigatedDamage(100, 500f));

        // Sát thương nhỏ vẫn gây tối thiểu 1 HP
        Assert.AreEqual(1, StatCalculator.CalculateMitigatedDamage(1, 500f));
        Assert.AreEqual(0, StatCalculator.CalculateMitigatedDamage(0, 25f));
    }

    [Test]
    public void STAT21_InvalidModifiers_NaNAndInfinityAreRejected()
    {
        List<StatModifier> mods = new List<StatModifier>
        {
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.NaN, "Bad.NaN"),
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, float.PositiveInfinity, "Bad.Inf"),
            new StatModifier(StatType.MaxHealth, StatModifierType.PercentMultiply, float.NegativeInfinity, "Bad.NegInf"),
            new StatModifier(StatType.MaxHealth, StatModifierType.Flat, 15f, "Good.Ring")
        };

        float result = StatCalculator.Calculate(100f, mods, 1f, 1000f);
        Assert.AreEqual(115f, result, 0.001f);
    }
}
