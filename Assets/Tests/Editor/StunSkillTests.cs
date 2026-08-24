using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class StunSkillTests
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
    public void StunEffect_AppliesConfiguredPositiveDuration()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateUnit("Source");
        object skill = CreateSkillDefinition("S_Stun", 101, 306, "{2.5}");

        InvokePrivate(manager, "InvokeSkill", skill, source, null, -1f);

        Assert.IsTrue(source.IsStunned);
        Assert.AreEqual(2.5f, source.StunRemainingSeconds, 0.001f);
    }

    [Test]
    public void Stun_UsesLongestRemainingDurationAndClearsOnDeath()
    {
        UnitLogic unit = CreateUnit("Target");

        unit.ApplyStun(2f);
        unit.ApplyStun(1f);
        Assert.AreEqual(2f, unit.StunRemainingSeconds, 0.001f);

        unit.ApplyStun(3f);
        Assert.AreEqual(3f, unit.StunRemainingSeconds, 0.001f);

        InvokePrivate(unit, "TickStun", 1f);
        Assert.AreEqual(2f, unit.StunRemainingSeconds, 0.001f);

        unit.ForceDie();
        Assert.IsFalse(unit.IsStunned);
    }

    [Test]
    public void Stun_AllowsOnlyPassiveBattleStartAndDeathUnitTriggers()
    {
        UnitLogic unit = CreateUnit("Target");
        unit.ApplyStun(1f);
        MethodInfo method = typeof(SkillRuntimeManager).GetMethod(
            "CanInvokeUnitSkillTrigger",
            BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(method);

        Assert.IsFalse((bool)method.Invoke(null, new object[] { unit, 4 }));
        Assert.IsTrue((bool)method.Invoke(null, new object[] { unit, 1 }));
        Assert.IsTrue((bool)method.Invoke(null, new object[] { unit, 3 }));
        Assert.IsTrue((bool)method.Invoke(null, new object[] { unit, 12 }));
    }

    private SkillRuntimeManager CreateManager()
    {
        GameObject managerObject = new GameObject("Stun Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateUnit(string unitName)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = 100;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, UnitFaction.Player, new List<TraitSO>());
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
