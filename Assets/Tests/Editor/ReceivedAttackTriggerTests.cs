using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class ReceivedAttackTriggerTests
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
    public void EveryNReceivedAttack_TriggersAfterTheConfiguredNumberOfNormalHits()
    {
        SkillRuntimeManager manager = CreateActiveManager();
        UnitLogic defender = CreateUnit("Defender", UnitFaction.Player, 100);
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Enemy, 100);
        RegisterDefinition(manager, CreateSkillDefinition("S_ReceivedHeal", 101, "{15,2}", 102, "{BaseHp,10}"));
        defender.unitDataConfig.skillIds = "{S_ReceivedHeal}";

        defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, attacker, true);
        Assert.AreEqual(90, defender.CurrentHp);

        defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, attacker, true);
        Assert.AreEqual(90, defender.CurrentHp);
    }

    [Test]
    public void EveryNReceivedAttack_DirectSkillDamageDoesNotCount()
    {
        SkillRuntimeManager manager = CreateActiveManager();
        UnitLogic defender = CreateUnit("Defender", UnitFaction.Player, 100);
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Enemy, 100);
        RegisterDefinition(manager, CreateSkillDefinition("S_ReceivedHeal", 101, "{15,2}", 102, "{BaseHp,10}"));
        defender.unitDataConfig.skillIds = "{S_ReceivedHeal}";

        defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, attacker);
        defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, attacker);

        Assert.AreEqual(80, defender.CurrentHp);
    }

    [Test]
    public void EveryNReceivedAttack_RemainsActiveWhileStunned()
    {
        SkillRuntimeManager manager = CreateActiveManager();
        UnitLogic defender = CreateUnit("Defender", UnitFaction.Player, 100);
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Enemy, 100);
        RegisterDefinition(manager, CreateSkillDefinition("S_StunnedReceivedHeal", 101, "{15,1}", 102, "{BaseHp,10}"));
        defender.unitDataConfig.skillIds = "{S_StunnedReceivedHeal}";
        defender.ApplyStun(3f);

        defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, attacker, true);

        Assert.IsTrue(defender.IsStunned);
        Assert.AreEqual(100, defender.CurrentHp);
    }

    [Test]
    public void NormalAttackHitResolved_IsNotRaisedForAHitThatKillsTheTarget()
    {
        CreateUnit("Attacker", UnitFaction.Enemy, 100);
        UnitLogic defender = CreateUnit("Defender", UnitFaction.Player, 10);
        int eventCount = 0;
        Action<UnitLogic, UnitLogic, int, AttackDamageTrack> handler = (target, attacker, damage, track) =>
        {
            if (target == defender)
            {
                eventCount++;
            }
        };

        UnitLogic.NormalAttackHitResolved += handler;
        try
        {
            defender.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, null, true);
        }
        finally
        {
            UnitLogic.NormalAttackHitResolved -= handler;
        }

        Assert.AreEqual(0, eventCount);
        Assert.IsFalse(defender.IsAlive);
    }

    [Test]
    public void EveryNReceivedAttack_InvalidIntervalIsNotRegistered()
    {
        SkillRuntimeManager manager = CreateActiveManager();
        RegisterDefinition(manager, CreateSkillDefinition("S_InvalidReceived", 101, "{15,1.5}", 102, "{BaseHp,10}"));

        FieldInfo definitionsField = typeof(SkillRuntimeManager).GetField("skillDefinitionsById", BindingFlags.Instance | BindingFlags.NonPublic);
        IDictionary definitions = definitionsField.GetValue(manager) as IDictionary;

        Assert.IsNotNull(definitions);
        Assert.IsFalse(definitions.Contains("S_InvalidReceived"));
    }

    private SkillRuntimeManager CreateActiveManager()
    {
        GameObject managerObject = new GameObject("Received Attack Trigger Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);
        return manager;
    }

    private UnitLogic CreateUnit(string unitName, UnitFaction faction, int maxHp)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = maxHp;
        data.fireDamage = 10;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        return unit;
    }

    private static object CreateSkillDefinition(string skillId, int targetType, string triggerType, int effectType, string effectParams)
    {
        Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
        SetField(definitionType, definition, "TargetType", targetType);
        SetField(definitionType, definition, "TriggerType", triggerType);
        SetField(definitionType, definition, "EffectType", effectType);
        SetField(definitionType, definition, "EffectParams", effectParams);
        return definition;
    }

    private static void RegisterDefinition(SkillRuntimeManager manager, object definition)
    {
        InvokePrivate(manager, "RegisterDefinition", definition);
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
