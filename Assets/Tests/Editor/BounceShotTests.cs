using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class BounceShotTests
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
    public void BounceShot_QueuesConfiguredShotsAndSnapshotsDamageWhenConsumed()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, new Vector3(0f, 0f), 100);
        shooter.fireDamage = 100;
        object skill = CreateSkillDefinition("S_Bounce", 101, 307, "{3,0.5*FireDamage,2}");

        InvokePrivate(manager, "InvokeSkill", skill, shooter, null, -1f);

        Assert.IsTrue(manager.TryConsumeBounceShot(shooter, out int firstBounces, out float firstDamage));
        Assert.AreEqual(3, firstBounces);
        Assert.AreEqual(50f, firstDamage, 0.001f);
        shooter.fireDamage = 200;
        Assert.IsTrue(manager.TryConsumeBounceShot(shooter, out int secondBounces, out float secondDamage));
        Assert.AreEqual(3, secondBounces);
        Assert.AreEqual(100f, secondDamage, 0.001f);
        Assert.IsFalse(manager.TryConsumeBounceShot(shooter, out _, out _));
    }

    [Test]
    public void BounceShot_PrefersNewEnemyThenMayReturnToAnEarlierEnemy()
    {
        UnitLogic shooter = CreateUnit("Shooter", UnitFaction.Player, new Vector3(-1f, 0f), 100);
        UnitLogic firstEnemy = CreateUnit("First", UnitFaction.Enemy, new Vector3(0f, 0f), 100);
        UnitLogic secondEnemy = CreateUnit("Second", UnitFaction.Enemy, new Vector3(1f, 0f), 100);
        UnitLogic thirdEnemy = CreateUnit("Third", UnitFaction.Enemy, new Vector3(2f, 0f), 100);
        UnitLogic.BounceProjectileContext context = new UnitLogic.BounceProjectileContext(3, 10f, firstEnemy);

        UnitLogic firstBounceTarget = FindBounceTarget(shooter, firstEnemy, context.HitTargets);
        Assert.AreSame(secondEnemy, firstBounceTarget);

        context.HitTargets.Add(secondEnemy);
        context.HitTargets.Add(thirdEnemy);
        UnitLogic returnTarget = FindBounceTarget(shooter, thirdEnemy, context.HitTargets);
        Assert.AreSame(secondEnemy, returnTarget);
    }

    private SkillRuntimeManager CreateManager()
    {
        GameObject managerObject = new GameObject("Bounce Shot Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateUnit(string unitName, UnitFaction faction, Vector3 position, int maxHp)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        unitObject.transform.position = position;
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = maxHp;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        return unit;
    }

    private object CreateSkillDefinition(string skillId, int targetType, int effectType, string effectParams)
    {
        Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
        SetField(definitionType, definition, "TargetType", targetType);
        SetField(definitionType, definition, "EffectType", effectType);
        SetField(definitionType, definition, "EffectParams", effectParams);
        return definition;
    }

    private static UnitLogic FindBounceTarget(UnitLogic shooter, UnitLogic currentTarget, List<UnitLogic> hitTargets)
    {
        MethodInfo method = typeof(UnitLogic).GetMethod("FindBounceTarget", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method);
        return (UnitLogic)method.Invoke(shooter, new object[] { currentTarget, hitTargets });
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
