using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class SkillRuntimeManagerTargetTests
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
    public void LowestHealthAlly_TargetsLowestCurrentHpAndExcludesSummons()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateBattlefieldUnit("Source", 100, 30);
        UnitLogic ally = CreateBattlefieldUnit("Ally", 20, 20);
        UnitLogic summon = CreateBattlefieldUnit("Summon", 100, 1);
        summon.SetSummoned(true);

        UnitLogic target = ResolveLowestHealthAlly(manager, source);

        Assert.AreSame(ally, target);
    }

    [Test]
    public void LowestHealthAlly_IncludesSourceAndKeepsActiveUnitOrderForTies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateBattlefieldUnit("First", 100, 20);
        CreateBattlefieldUnit("Second", 100, 20);

        UnitLogic target = ResolveLowestHealthAlly(manager, source);

        Assert.AreSame(source, target);
    }

    [Test]
    public void DamagingEnemy_TargetsTheEnemyPassedByTheDamageEvent()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic damagedUnit = CreateBattlefieldUnit("Damaged", 100, 80);
        UnitLogic attacker = CreateBattlefieldUnit("Attacker", 100, 100);
        attacker.SetFaction(UnitFaction.Enemy);

        UnitLogic target = ResolveSingleTarget(manager, 203, damagedUnit, attacker);

        Assert.AreSame(attacker, target);
    }

    [Test]
    public void FarthestEnemy_TargetsFarthestEnemyAndKeepsActiveUnitOrderForTies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateBattlefieldUnit("Source", 100, 100);
        source.transform.position = Vector3.zero;

        UnitLogic nearbyEnemy = CreateBattlefieldUnit("NearbyEnemy", 100, 100);
        nearbyEnemy.SetFaction(UnitFaction.Enemy);
        nearbyEnemy.transform.position = new Vector3(1f, 0f, 0f);

        UnitLogic firstFarthestEnemy = CreateBattlefieldUnit("FirstFarthestEnemy", 100, 100);
        firstFarthestEnemy.SetFaction(UnitFaction.Enemy);
        firstFarthestEnemy.transform.position = new Vector3(5f, 0f, 0f);

        UnitLogic equallyFarEnemy = CreateBattlefieldUnit("EquallyFarEnemy", 100, 100);
        equallyFarEnemy.SetFaction(UnitFaction.Enemy);
        equallyFarEnemy.transform.position = new Vector3(-5f, 0f, 0f);

        UnitLogic target = ResolveSingleTarget(manager, 204, source, null);

        Assert.AreSame(firstFarthestEnemy, target);
    }

    private SkillRuntimeManager CreateManager()
    {
        GridManager gridManager = GridManager.Instance;
        if (gridManager == null)
        {
            GameObject gridObject = new GameObject("Skill Target Test Grid");
            createdObjects.Add(gridObject);
            gridManager = gridObject.AddComponent<GridManager>();
        }
        else
        {
            borrowedGridManager = gridManager;
            borrowedBattlefieldContainer = gridManager.battlefieldContainer;
        }

        GameObject battlefieldObject = new GameObject("Skill Target Test Battlefield");
        createdObjects.Add(battlefieldObject);
        battlefieldContainer = battlefieldObject.transform;
        gridManager.battlefieldContainer = battlefieldContainer;

        GameObject managerObject = new GameObject("Skill Target Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateBattlefieldUnit(string unitName, int maxHp, int currentHp)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = maxHp;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        unit.InitializeFromConfig(data, UnitFaction.Player, new List<TraitSO>());
        unit.transform.SetParent(battlefieldContainer, false);
        unit.SetGridPosition(Vector2Int.zero);
        unit.SetCurrentHp(currentHp);
        return unit;
    }

    private UnitLogic ResolveLowestHealthAlly(SkillRuntimeManager manager, UnitLogic source)
    {
        return ResolveSingleTarget(manager, 112, source, null);
    }

    private UnitLogic ResolveSingleTarget(SkillRuntimeManager manager, int targetType, UnitLogic source, UnitLogic eventTarget)
    {
        List<UnitLogic> targets = new List<UnitLogic>();
        MethodInfo method = typeof(SkillRuntimeManager).GetMethod(
            "ResolveTargets",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, "ResolveTargets was not found.");
        method.Invoke(manager, new object[] { targetType, source, eventTarget, targets });
        Assert.AreEqual(1, targets.Count);
        return targets[0];
    }
}
