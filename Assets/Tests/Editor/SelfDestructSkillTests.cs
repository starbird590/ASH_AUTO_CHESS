using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SelfDestructSkillTests
{
    private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();
    private Transform battlefieldContainer;
    private GridManager borrowedGridManager;
    private Transform borrowedBattlefieldContainer;

    [TearDown]
    public void TearDown()
    {
        if (borrowedGridManager != null)
        {
            borrowedGridManager.battlefieldContainer = borrowedBattlefieldContainer;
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
    public void SelfDestruct_DamagesOnlyHostileUnitsInItsThreeByThreeGridAndThenDies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateUnit("Bomber", UnitFaction.Enemy, new Vector2Int(2, 2));
        UnitLogic adjacentEnemy = CreateUnit("Adjacent Enemy", UnitFaction.Player, new Vector2Int(3, 3));
        UnitLogic sameCellEnemy = CreateUnit("Same Cell Enemy", UnitFaction.Player, new Vector2Int(2, 2));
        UnitLogic distantEnemy = CreateUnit("Distant Enemy", UnitFaction.Player, new Vector2Int(4, 2));
        UnitLogic adjacentFriendly = CreateUnit("Adjacent Friendly", UnitFaction.Enemy, new Vector2Int(1, 2));
        object skill = CreateSkillDefinition("S00901", "currentHp*2");
        List<UnitLogic> explosionTargets = new List<UnitLogic>();

        CollectionAssert.Contains(UnitLogic.ActiveUnits, adjacentEnemy, "Enemy was not registered as active.");
        Assert.IsTrue(adjacentEnemy.HasGridPosition, "Enemy has no battlefield coordinate.");
        Assert.IsTrue((bool)InvokePrivate(manager, "IsBattlefieldUnit", adjacentEnemy), "Enemy is not recognized as a battlefield unit.");
        Assert.IsTrue((bool)InvokePrivate(manager, "IsHostile", source, adjacentEnemy), "Enemy is not recognized as hostile.");
        InvokePrivate(manager, "CollectSelfDestructTargets", source, explosionTargets);

        CollectionAssert.Contains(explosionTargets, adjacentEnemy);
        CollectionAssert.Contains(explosionTargets, sameCellEnemy);
        CollectionAssert.DoesNotContain(explosionTargets, distantEnemy);
        CollectionAssert.DoesNotContain(explosionTargets, adjacentFriendly);

        LogAssert.Expect(LogType.Error, new Regex("Destroy may not be called from edit mode"));
        InvokePrivate(manager, "ApplySelfDestruct", skill, source);

        Assert.IsFalse(source.IsAlive);
        Assert.IsFalse(adjacentEnemy.IsAlive);
        Assert.IsFalse(sameCellEnemy.IsAlive);
        Assert.IsTrue(distantEnemy.IsAlive);
        Assert.IsTrue(adjacentFriendly.IsAlive);
    }

    private SkillRuntimeManager CreateManager()
    {
        GridManager gridManager = GridManager.Instance;
        if (gridManager == null)
        {
            GameObject gridObject = new GameObject("Self Destruct Test Grid");
            createdObjects.Add(gridObject);
            gridManager = gridObject.AddComponent<GridManager>();
        }
        else
        {
            borrowedGridManager = gridManager;
            borrowedBattlefieldContainer = gridManager.battlefieldContainer;
        }

        GameObject battlefieldObject = new GameObject("Self Destruct Test Battlefield");
        createdObjects.Add(battlefieldObject);
        battlefieldContainer = battlefieldObject.transform;
        gridManager.battlefieldContainer = battlefieldContainer;
        GameObject managerObject = new GameObject("Self Destruct Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateUnit(string unitName, UnitFaction faction, Vector2Int gridPosition)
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
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        if (battlefieldContainer != null)
        {
            unit.transform.SetParent(battlefieldContainer, false);
        }
        SetField(typeof(UnitLogic), unit, "hasGridPosition", true);
        SetField(typeof(UnitLogic), unit, "gridPosition", gridPosition);
        InvokePrivate(unit, "OnEnable");
        return unit;
    }

    private object CreateSkillDefinition(string skillId, string effectParams)
    {
        Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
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
