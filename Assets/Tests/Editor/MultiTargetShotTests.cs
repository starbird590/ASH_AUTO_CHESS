using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class MultiTargetShotTests
{
    private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = createdObjects.Count - 1; i >= 0; i--)
        {
            if (createdObjects[i] != null)
            {
                UnityEngine.Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void MultiTargetShot_QueuesShotsAndEvaluatesPercentageWhenConsumed()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 5);
        object skill = CreateSkillDefinition("S_Multi", 101, 310, "{2,4,50+0.1*FireDamage}");

        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);

        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int firstTargets, out float firstPercentage));
        Assert.AreEqual(4, firstTargets);
        Assert.AreEqual(60f, firstPercentage, 0.001f);

        shooter.fireDamage = 200;
        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int secondTargets, out float secondPercentage));
        Assert.AreEqual(4, secondTargets);
        Assert.AreEqual(70f, secondPercentage, 0.001f);
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));
    }

    [Test]
    public void MultiTargetShot_ReapplicationsKeepFirstInFirstOutBatchParameters()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 5);
        object firstBatch = CreateSkillDefinition("S_FirstBatch", 101, 310, "{1,2,50}");
        object secondBatch = CreateSkillDefinition("S_SecondBatch", 101, 310, "{1,4,80}");

        InvokePrivate(manager, "InvokeSkill", firstBatch, shooter, null, -1f);
        InvokePrivate(manager, "InvokeSkill", secondBatch, shooter, null, -1f);

        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int firstTargets, out float firstPercentage));
        Assert.AreEqual(2, firstTargets);
        Assert.AreEqual(50f, firstPercentage, 0.001f);
        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int secondTargets, out float secondPercentage));
        Assert.AreEqual(4, secondTargets);
        Assert.AreEqual(80f, secondPercentage, 0.001f);
    }

    [Test]
    public void MultiTargetShot_PersistsWhileUnitIsInactiveAndClearsAtBattleEnd()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 5);
        object skill = CreateSkillDefinition("S_PersistentCharge", 101, 310, "{2,3,50}");
        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);

        shooter.gameObject.SetActive(false);
        shooter.gameObject.SetActive(true);
        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int maxTargets, out float percentage));
        Assert.AreEqual(3, maxTargets);
        Assert.AreEqual(50f, percentage, 0.001f);

        manager.HandleBattleEnded();
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));
    }

    [Test]
    public void MultiTargetShot_RejectsNonIntegerShotOrTargetCounts()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 5);

        object fractionalShots = CreateSkillDefinition("S_FractionalShots", 101, 310, "{1.5,4,50}");
        InvokePrivate(manager, "InvokeSkill", fractionalShots, shooter, null, -1f);
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));

        object fractionalTargets = CreateSkillDefinition("S_FractionalTargets", 101, 310, "{1,4.5,50}");
        InvokePrivate(manager, "InvokeSkill", fractionalTargets, shooter, null, -1f);
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));
    }

    [Test]
    public void MultiTargetShot_InvalidPercentageConsumesChargeAndFallsBackToNormalShot()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 5);
        object skill = CreateSkillDefinition("S_InvalidPercentage", 101, 310, "{1,4,0}");

        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);

        Assert.IsTrue(manager.TryConsumeMultiTargetShot(shooter, out int maxTargets, out float percentage));
        Assert.AreEqual(1, maxTargets);
        Assert.AreEqual(100f, percentage, 0.001f);
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));
    }

    [Test]
    public void MultiTargetShot_DamagesPrimaryAndEligibleAdditionalTargetsOnce()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 200, 100, 3);
        UnitLogic primary = CreateUnit("Primary", UnitFaction.Enemy, new Vector3(2f, 0f), 200, 10, 3);
        UnitLogic nearby = CreateUnit("Nearby", UnitFaction.Enemy, new Vector3(1f, 0f), 200, 10, 3);
        UnitLogic third = CreateUnit("Third", UnitFaction.Enemy, new Vector3(0f, 2f), 200, 10, 3);
        UnitLogic outOfRange = CreateUnit("OutOfRange", UnitFaction.Enemy, new Vector3(4f, 0f), 200, 10, 3);
        object skill = CreateSkillDefinition("S_MultiDamage", 101, 310, "{1,3,50}");
        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);

        InvokePrivate(shooter, "PerformFireAttack", primary);

        Assert.AreEqual(150, primary.currentHp);
        Assert.AreEqual(150, nearby.currentHp);
        Assert.AreEqual(150, third.currentHp);
        Assert.AreEqual(200, outOfRange.currentHp);
    }

    [Test]
    public void MultiTargetShot_OneBounceChargeGivesEveryInitialBulletAnIndependentBounce()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 300, 100, 3);
        UnitLogic primary = CreateUnit("Primary", UnitFaction.Enemy, new Vector3(1f, 0f), 300, 10, 3);
        UnitLogic second = CreateUnit("Second", UnitFaction.Enemy, new Vector3(2f, 0f), 300, 10, 3);
        UnitLogic third = CreateUnit("Third", UnitFaction.Enemy, new Vector3(0f, 2f), 300, 10, 3);

        object multiSkill = CreateSkillDefinition("S_MultiBounce", 101, 310, "{1,3,50}");
        object bounceSkill = CreateSkillDefinition("S_BounceForVolley", 101, 307, "{1,10,1}");
        InvokePrivate(manager, "InvokeSkill", multiSkill, shooter, null, -1f);
        InvokePrivate(manager, "InvokeSkill", bounceSkill, shooter, null, -1f);

        int hpBefore = primary.currentHp + second.currentHp + third.currentHp;
        InvokePrivate(shooter, "PerformFireAttack", primary);
        int hpAfter = primary.currentHp + second.currentHp + third.currentHp;

        Assert.AreEqual(180, hpBefore - hpAfter);
        Assert.IsFalse(manager.TryConsumeBounceShot(shooter, out _, out _));
        Assert.IsFalse(manager.TryConsumeMultiTargetShot(shooter, out _, out _));
    }

    [Test]
    public void MultiTargetShot_ConsumesAmmoAndRaisesFireAttackEventOncePerVolley()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, Vector3.zero, 300, 100, 3);
        UnitLogic primary = CreateUnit("Primary", UnitFaction.Enemy, new Vector3(1f, 0f), 300, 10, 3);
        CreateUnit("Second", UnitFaction.Enemy, new Vector3(2f, 0f), 300, 10, 3);
        CreateUnit("Third", UnitFaction.Enemy, new Vector3(0f, 2f), 300, 10, 3);
        object skill = CreateSkillDefinition("S_OneAttackEvent", 101, 310, "{1,3,50}");
        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);
        SetField(typeof(UnitLogic), shooter, "currentTarget", primary);
        SetField(typeof(UnitLogic), shooter, "attackCooldown", 0f);

        int fireAttackEvents = 0;
        Action<UnitLogic, UnitLogic> handler = (source, target) =>
        {
            if (source == shooter && target == primary)
            {
                fireAttackEvents++;
            }
        };

        int ammoBefore = shooter.currentAmmo;
        UnitLogic.FireAttackPerformed += handler;
        try
        {
            InvokePrivate(shooter, "TickAttack");
        }
        finally
        {
            UnitLogic.FireAttackPerformed -= handler;
        }

        Assert.AreEqual(1, fireAttackEvents);
        Assert.AreEqual(ammoBefore - 1, shooter.currentAmmo);
    }

    private SkillRuntimeManager CreateManager()
    {
        GameObject managerObject = new GameObject("Multi Target Shot Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateUnit(
        string unitName,
        UnitFaction faction,
        Vector3 position,
        int maxHp,
        int fireDamage,
        int fireRange)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        unitObject.transform.position = position;
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = maxHp;
        data.fireDamage = fireDamage;
        data.fireRange = fireRange;
        data.ammo = 10;
        data.ammoSpeed = 1;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        unit.critRate = 0f;
        InvokePrivate(unit, "OnEnable");
        return unit;
    }

    private static object CreateSkillDefinition(string skillId, int targetType, int effectType, string effectParams)
    {
        Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
        SetField(definitionType, definition, "TargetType", targetType);
        SetField(definitionType, definition, "EffectType", effectType);
        SetField(definitionType, definition, "EffectParams", effectParams);
        return definition;
    }

    private static object InvokePrivate(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }

    private static void SetField(Type type, object instance, string fieldName, object value)
    {
        FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        field.SetValue(instance, value);
    }
}
