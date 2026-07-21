using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class DistanceAttackAmplifierTests
{
    [Test]
    public void GetDamageMultiplier_UsesFlooredGridDistanceAndAddsCappedBonusesFromDifferentSkills()
    {
        DistanceAttackAmplifier amplifier = new DistanceAttackAmplifier();
        amplifier.AddOrUpdate("S01001", 10f, 30f);
        amplifier.AddOrUpdate("S01002", 5f, 20f);

        Assert.AreEqual(1.45f, amplifier.GetDamageMultiplier(3.8f), 0.0001f);
    }

    [Test]
    public void AddOrUpdate_SameSkillIdDoesNotStackAndRemovalStopsItsFutureBonus()
    {
        DistanceAttackAmplifier amplifier = new DistanceAttackAmplifier();
        amplifier.AddOrUpdate("S01001", 10f, 30f);
        amplifier.AddOrUpdate("S01001", 5f, 20f);

        Assert.AreEqual(1.15f, amplifier.GetDamageMultiplier(3f), 0.0001f);

        Assert.IsTrue(amplifier.Remove("S01001"));
        Assert.AreEqual(1f, amplifier.GetDamageMultiplier(3f), 0.0001f);
    }

    [Test]
    public void AddOrUpdate_RejectsNonPositivePercentages()
    {
        DistanceAttackAmplifier amplifier = new DistanceAttackAmplifier();

        Assert.IsFalse(amplifier.AddOrUpdate("S01001", 0f, 30f));
        Assert.IsFalse(amplifier.AddOrUpdate("S01001", 10f, -1f));
        Assert.AreEqual(1f, amplifier.GetDamageMultiplier(5f), 0.0001f);
    }
}

public sealed class CombatRuleCalculatorTests
{
    [Test]
    public void ResolveAttribute_AggregatesModesInsideSkillAndRoundsAtEachSkillBoundary()
    {
        List<CombatAttributeSkill> skills = new List<CombatAttributeSkill>
        {
            new CombatAttributeSkill(
                "A",
                new CombatAttributeContribution(AttributeCalculationMode.Flat, 2.4f),
                new CombatAttributeContribution(AttributeCalculationMode.BasePercent, 0.10f),
                new CombatAttributeContribution(AttributeCalculationMode.MultiplierPercent, 0.05f)),
            new CombatAttributeSkill(
                "B",
                new CombatAttributeContribution(AttributeCalculationMode.Flat, 2.4f))
        };

        float result = CombatRuleCalculator.ResolveAttribute(
            battleBaseValue: 100f,
            skills: skills,
            integerOutput: true,
            minimum: 0f,
            maximum: float.PositiveInfinity);

        Assert.AreEqual(120f, result);
    }

    [Test]
    public void ResolveArmor_UsesMagnitudeForPercentModesAndClampsOrdinarySkillsToBaseFloor()
    {
        List<CombatAttributeSkill> skills = new List<CombatAttributeSkill>
        {
            new CombatAttributeSkill(
                "A",
                new CombatAttributeContribution(AttributeCalculationMode.Flat, 30f)),
            new CombatAttributeSkill(
                "B",
                new CombatAttributeContribution(AttributeCalculationMode.BasePercent, -0.50f))
        };

        float result = CombatRuleCalculator.ResolveArmor(-20f, skills, armorBreak: 12.4f);

        Assert.AreEqual(-12f, result);
    }

    [TestCase(100f, 0f, 0f, 0.5f)]
    [TestCase(-100f, 0f, -100f, 1.5f)]
    [TestCase(100f, 1.5f, 0f, 1f)]
    public void ResolveArmorMultiplier_UsesMirroredNegativeCurveAndUncappedPercentagePenetration(
        float armor,
        float penetrationPercent,
        float armorFloor,
        float expected)
    {
        float effectiveArmor = CombatRuleCalculator.ResolveEffectiveArmor(
            armor,
            penetrationPercent,
            flatPenetration: 0f,
            armorFloor: armorFloor);

        Assert.AreEqual(expected, CombatRuleCalculator.ResolveArmorMultiplier(effectiveArmor), 0.0001f);
    }

    [Test]
    public void ResolveDamage_AggregatesInsideSkillAndRoundsUpAcrossSkillBoundaries()
    {
        List<CombatDamageSkill> skills = new List<CombatDamageSkill>
        {
            new CombatDamageSkill("A", amplification: 1f, reduction: 0f, flatReduction: 10f),
            new CombatDamageSkill("B", amplification: 0f, reduction: 0.30f, flatReduction: 0f),
            new CombatDamageSkill("C", amplification: 0f, reduction: 0.30f, flatReduction: 0f)
        };

        int result = CombatRuleCalculator.ResolveDamage(20f, skills);

        Assert.AreEqual(15, result);
        Assert.AreEqual(0, CombatRuleCalculator.ResolveDamage(0f, skills));
    }
}

public sealed class UnitDamagePipelineTests
{
    private readonly List<Object> createdObjects = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = createdObjects.Count - 1; i >= 0; i--)
        {
            if (createdObjects[i] != null)
            {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void ReceiveDamage_ReturnsShieldAndHealthDamageButExcludesOverkill()
    {
        UnitLogic target = CreateUnit(baseHp: 10, armor: 0);
        target.AddTemporaryShield(5);

        int actualDamage = target.ReceiveDamage(1000f, 0f, 0f, AttackDamageTrack.Fire, null);

        Assert.AreEqual(15, actualDamage);
        Assert.AreEqual(0, target.CurrentHp);
        Assert.AreEqual(0, target.TemporaryShield);
    }

    [Test]
    public void ReceiveTrueDamage_UsesDamageModifiersAndShieldButSkipsArmor()
    {
        UnitLogic target = CreateUnit(baseHp: 100, armor: 1000);
        target.AddTemporaryShield(10);
        target.AddCombatModifier(CombatModifierType.IndependentAmp, "skill", 0.5f);

        int actualDamage = target.ReceiveTrueDamage(20f, AttackDamageTrack.Fire, null);

        Assert.AreEqual(30, actualDamage);
        Assert.AreEqual(80, target.CurrentHp);
        Assert.AreEqual(0, target.TemporaryShield);
    }

    [Test]
    public void ReceiveTrueDamage_AppliesSourceSkillsBeforeTargetSkillsAndSumsSameSkillEffects()
    {
        UnitLogic attacker = CreateUnit(baseHp: 100, armor: 0);
        UnitLogic target = CreateUnit(baseHp: 100, armor: 0);
        attacker.AddCombatModifier(CombatModifierType.IndependentAmp, "source-skill", 0.2f);
        attacker.AddCombatModifier(CombatModifierType.IndependentAmp, "source-skill", 0.3f);
        target.AddCombatModifier(CombatModifierType.IndependentReduction, "target-skill", 0.2f);

        int actualDamage = target.ReceiveTrueDamage(10f, AttackDamageTrack.Fire, attacker);

        Assert.AreEqual(12, actualDamage);
        Assert.AreEqual(88, target.CurrentHp);
    }

    [Test]
    public void LoseHealthDirectly_BypassesArmorDamageModifiersAndShield()
    {
        UnitLogic target = CreateUnit(baseHp: 100, armor: 1000);
        target.AddTemporaryShield(10);
        target.AddCombatModifier(CombatModifierType.IndependentReduction, "skill", 0.9f);
        target.AddCombatModifier(CombatModifierType.FlatReduction, "skill", 999f);

        int healthLost = target.LoseHealthDirectly(20f);

        Assert.AreEqual(20, healthLost);
        Assert.AreEqual(80, target.CurrentHp);
        Assert.AreEqual(10, target.TemporaryShield);
    }

    private UnitLogic CreateUnit(int baseHp, int armor)
    {
        GameObject unitObject = new GameObject("Damage Pipeline Test Unit");
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.baseHp = baseHp;
        data.baseArmor = armor;
        data.bayonetArmor = armor;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, UnitFaction.Player, new List<TraitSO>());
        return unit;
    }
}
