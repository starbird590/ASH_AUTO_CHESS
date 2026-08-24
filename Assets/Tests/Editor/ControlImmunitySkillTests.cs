using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class ControlImmunitySkillTests
{
    private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();
    private GridManager previousGridManager;
    private Transform previousBattlefieldContainer;
    private bool capturedGridState;
    private Transform battlefieldContainer;

    [TearDown]
    public void TearDown()
    {
        if (capturedGridState)
        {
            if (previousGridManager != null)
            {
                previousGridManager.battlefieldContainer = previousBattlefieldContainer;
            }

            SetGridManagerInstance(previousGridManager);
        }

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
    public void ControlImmunity_CleansesCurrentStunAndRejectsLaterStun()
    {
        UnitLogic unit = CreateUnit("Target", UnitFaction.Player, Vector2.zero);
        unit.ApplyStun(3f);

        Assert.IsTrue(unit.ApplyControlImmunity(5f));
        Assert.IsFalse(unit.IsStunned);
        Assert.IsTrue(unit.IsControlImmune);

        unit.ApplyStun(4f);
        Assert.IsFalse(unit.IsStunned);
    }

    [Test]
    public void ControlImmunity_ReapplicationNeverShortensAndWholeBattleDominates()
    {
        UnitLogic unit = CreateUnit("Target", UnitFaction.Player, Vector2.zero);

        Assert.IsTrue(unit.ApplyControlImmunity(5f));
        float firstRemaining = unit.ControlImmunityRemainingSeconds;
        Assert.IsTrue(unit.ApplyControlImmunity(1f));
        Assert.GreaterOrEqual(unit.ControlImmunityRemainingSeconds, firstRemaining - 0.01f);

        Assert.IsTrue(unit.ApplyControlImmunity(-1f));
        Assert.AreEqual(-1f, unit.ControlImmunityRemainingSeconds);
        Assert.IsTrue(unit.ApplyControlImmunity(2f));
        Assert.AreEqual(-1f, unit.ControlImmunityRemainingSeconds);
    }

    [Test]
    public void ControlImmunity_AreaDefaultsToAllies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic ally = CreateUnit("Ally", UnitFaction.Player, new Vector2(1f, 0f));
        UnitLogic enemy = CreateUnit("Enemy", UnitFaction.Enemy, new Vector2(0f, 1f));
        object skill = CreateSkillDefinition("S_ControlImmunityArea", 101, 309, "{5,1.5}");

        InvokePrivate(manager, "InvokeSkill", skill, source, null, -1f);

        Assert.IsTrue(source.IsControlImmune);
        Assert.IsTrue(ally.IsControlImmune);
        Assert.IsFalse(enemy.IsControlImmune);
    }

    [Test]
    public void ControlImmunity_PersistsAcrossDeathButCannotBeAppliedToDeadUnit()
    {
        UnitLogic unit = CreateUnit("Target", UnitFaction.Player, Vector2.zero);
        Assert.IsTrue(unit.ApplyControlImmunity(-1f));

        unit.ForceDie();
        Assert.IsTrue(unit.IsControlImmune);
        Assert.IsFalse(unit.ApplyControlImmunity(5f));

        unit.ReviveWithHp(50);
        Assert.IsTrue(unit.IsControlImmune);
    }

    [Test]
    public void DeadTargetRejectsOrdinaryEffectsButReviveStillWorks()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic unit = CreateUnit("Target", UnitFaction.Player, Vector2.zero);
        unit.ForceDie();

        object immunity = CreateSkillDefinition("S_DeadImmunity", 101, 309, "{5}");
        InvokePrivate(manager, "InvokeSkill", immunity, unit, null, -1f);
        Assert.IsFalse(unit.IsControlImmune);

        object revive = CreateSkillDefinition("S_Revive", 101, 300, "{Revive,50,0,1}");
        ReviveChargeLedger reviveLedger = (ReviveChargeLedger)GetField(
            typeof(SkillRuntimeManager),
            manager,
            "reviveChargeLedger");
        reviveLedger.BeginDeath(unit);
        InvokePrivate(manager, "InvokeSkill", revive, unit, null, -1f);
        reviveLedger.EndDeath(unit);
        Assert.IsTrue(unit.IsAlive);
        Assert.AreEqual(50, unit.CurrentHp);
    }

    [Test]
    public void DeadSourceCanStillApplyDeathEffectToLivingEnemy()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateUnit("Dead Source", UnitFaction.Player, Vector2.zero);
        UnitLogic enemy = CreateUnit("Living Enemy", UnitFaction.Enemy, new Vector2(1f, 0f));
        source.ForceDie();
        int hpBefore = enemy.CurrentHp;
        object damage = CreateSkillDefinition("S_DeathDamage", 202, 201, "{10}");

        InvokePrivate(manager, "InvokeSkill", damage, source, null, -1f);

        Assert.Less(enemy.CurrentHp, hpBefore);
    }

    private SkillRuntimeManager CreateManager()
    {
        EnsureBattlefield();
        GameObject managerObject = new GameObject("Control Immunity Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private void EnsureBattlefield()
    {
        if (battlefieldContainer != null)
        {
            return;
        }

        GridManager gridManager = GridManager.Instance;
        previousGridManager = gridManager;
        previousBattlefieldContainer = gridManager != null ? gridManager.battlefieldContainer : null;
        capturedGridState = true;
        if (gridManager == null)
        {
            GameObject gridObject = new GameObject("Control Immunity Test Grid");
            createdObjects.Add(gridObject);
            gridManager = gridObject.AddComponent<GridManager>();
            SetGridManagerInstance(gridManager);
        }

        GameObject battlefieldObject = new GameObject("Control Immunity Test Battlefield");
        createdObjects.Add(battlefieldObject);
        battlefieldContainer = battlefieldObject.transform;
        gridManager.battlefieldContainer = battlefieldContainer;
    }

    private UnitLogic CreateUnit(string unitName, UnitFaction faction, Vector2 position)
    {
        EnsureBattlefield();
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = 100;
        data.fireDamage = 10;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        unit.transform.SetParent(battlefieldContainer, false);
        unit.transform.localPosition = new Vector3(position.x, position.y, 0f);
        unit.SetGridPosition(Vector2Int.RoundToInt(position));
        unit.SetCombatEnabled(true);
        InvokePrivate(unit, "OnEnable");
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

    private static object GetField(Type type, object instance, string fieldName)
    {
        FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        return field.GetValue(instance);
    }

    private static void SetGridManagerInstance(GridManager value)
    {
        PropertyInfo property = typeof(GridManager).GetProperty(
            "Instance",
            BindingFlags.Static | BindingFlags.Public);
        Assert.IsNotNull(property);
        MethodInfo setter = property.GetSetMethod(true);
        Assert.IsNotNull(setter);
        setter.Invoke(null, new object[] { value });
    }
}
