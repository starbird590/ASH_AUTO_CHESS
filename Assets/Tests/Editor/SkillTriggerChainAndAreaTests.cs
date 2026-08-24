using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class SkillTriggerChainAndAreaTests
{
    private readonly List<UnityEngine.Object> createdObjects = new List<UnityEngine.Object>();
    private GridManager borrowedGridManager;
    private Transform borrowedBattlefieldContainer;
    private Transform battlefieldContainer;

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
    public void AreaDamage_UsesCircularGridDistanceAndDefaultsToEnemies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic diagonalEnemy = CreateBattlefieldUnit("Diagonal Enemy", UnitFaction.Enemy, new Vector2(1f, 1f));
        UnitLogic outsideEnemy = CreateBattlefieldUnit("Outside Enemy", UnitFaction.Enemy, new Vector2(2f, 0f));
        UnitLogic nearbyAlly = CreateBattlefieldUnit("Nearby Ally", UnitFaction.Player, new Vector2(1f, 0f));
        object skill = CreateSkillDefinition("S_AreaDamage", 101, "1", 201, "{10,1.5}");

        int diagonalHpBefore = diagonalEnemy.CurrentHp;
        int outsideHpBefore = outsideEnemy.CurrentHp;
        int allyHpBefore = nearbyAlly.CurrentHp;
        InvokePrivate(manager, "InvokeSkill", skill, source, null, -1f);

        Assert.Less(diagonalEnemy.CurrentHp, diagonalHpBefore);
        Assert.AreEqual(outsideHpBefore, outsideEnemy.CurrentHp);
        Assert.AreEqual(allyHpBefore, nearbyAlly.CurrentHp);
    }

    [Test]
    public void AreaStun_AllRelationIncludesSourceAlliesAndEnemies()
    {
        SkillRuntimeManager manager = CreateManager();
        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic ally = CreateBattlefieldUnit("Ally", UnitFaction.Player, new Vector2(1f, 0f));
        UnitLogic enemy = CreateBattlefieldUnit("Enemy", UnitFaction.Enemy, new Vector2(0f, 1f));
        object skill = CreateSkillDefinition("S_AreaStun", 101, "1", 306, "{2,1.5,All}");

        InvokePrivate(manager, "InvokeSkill", skill, source, null, -1f);

        Assert.IsTrue(source.IsStunned);
        Assert.IsTrue(ally.IsStunned);
        Assert.IsTrue(enemy.IsStunned);
    }

    [Test]
    public void FixedCharge_PausesChainUntilLockedDestinationIsReached()
    {
        SkillRuntimeManager manager = CreateManager();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);

        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic anchor = CreateBattlefieldUnit("Anchor", UnitFaction.Enemy, new Vector2(2f, 0f));
        UnitLogic landingVictim = CreateBattlefieldUnit("Landing Victim", UnitFaction.Enemy, new Vector2(1.9f, 0f));

        RegisterDefinition(manager, CreateSkillDefinition("S_Charge", 204, "1", 308, "{2}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_Damage", 101, "1", 201, "{10,0.25}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_Stun", 101, "1", 306, "{2,0.25}"));
        source.unitDataConfig.skillIds = "{S_Charge,S_Damage,S_Stun}";

        int hpBefore = landingVictim.CurrentHp;
        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);

        Assert.IsTrue(source.IsFixedCharging);
        Assert.AreEqual(hpBefore, landingVictim.CurrentHp);
        Assert.IsFalse(landingVictim.IsStunned);

        anchor.transform.localPosition = new Vector3(4f, 0f, 0f);
        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);
        Assert.AreEqual(hpBefore, landingVictim.CurrentHp);
        Assert.IsFalse(landingVictim.IsStunned);

        InvokePrivate(source, "TickFixedCharge", 1f);

        Assert.IsFalse(source.IsFixedCharging);
        Assert.AreEqual(2f, source.transform.localPosition.x, 0.001f);
        Assert.Less(landingVictim.CurrentHp, hpBefore);
        Assert.IsTrue(landingVictim.IsStunned);
    }

    [Test]
    public void FixedCharge_ContinuesWhileStunnedAndDeathCancelsCompletion()
    {
        CreateManager();
        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        bool? completed = null;

        Assert.IsTrue(source.TryBeginFixedCharge(new Vector3(2f, 0f, 0f), 1f, success => completed = success));
        source.ApplyStun(2f);
        InvokePrivate(source, "TickStun", 0.5f);
        InvokePrivate(source, "TickFixedCharge", 0.5f);

        Assert.AreEqual(0.5f, source.transform.localPosition.x, 0.001f);
        Assert.AreEqual(1.5f, source.StunRemainingSeconds, 0.001f);
        Assert.IsNull(completed);

        source.ForceDie();

        Assert.AreEqual(false, completed);
        Assert.IsFalse(source.IsFixedCharging);
    }

    [Test]
    public void FixedCharge_AllowsIndependentDamagedTriggerBranch()
    {
        SkillRuntimeManager manager = CreateManager();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);

        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic anchor = CreateBattlefieldUnit("Anchor", UnitFaction.Enemy, new Vector2(2f, 0f));
        RegisterDefinition(manager, CreateSkillDefinition("S_Charge", 204, "1", 308, "{1}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_DamagedHeal", 101, "4", 102, "{BaseHp,10}"));
        source.unitDataConfig.skillIds = "{S_Charge,S_DamagedHeal}";

        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);
        Assert.IsTrue(source.IsFixedCharging);

        source.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, anchor);

        Assert.AreEqual(source.MaxHp, source.CurrentHp);
        Assert.IsTrue(source.IsFixedCharging);
    }

    [Test]
    public void FixedCharge_AllowsIndependentPeriodicBranchToKeepTiming()
    {
        SkillRuntimeManager manager = CreateManager();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);

        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic anchor = CreateBattlefieldUnit("Anchor", UnitFaction.Enemy, new Vector2(2f, 0f));
        RegisterDefinition(manager, CreateSkillDefinition("S_Charge", 204, "1", 308, "{1}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_PeriodicHeal", 101, "{2,1}", 102, "{BaseHp,10}"));
        source.unitDataConfig.skillIds = "{S_Charge,S_PeriodicHeal}";
        source.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, anchor);

        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);
        Assert.IsTrue(source.IsFixedCharging);

        InvokePrivate(manager, "TickPeriodicSkills", 1f);

        Assert.AreEqual(source.MaxHp, source.CurrentHp);
        Assert.IsTrue(source.IsFixedCharging);
    }

    [Test]
    public void FixedCharge_AllowsIndependentCriticalResultBranch()
    {
        SkillRuntimeManager manager = CreateManager();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);

        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic anchor = CreateBattlefieldUnit("Anchor", UnitFaction.Enemy, new Vector2(2f, 0f));
        RegisterDefinition(manager, CreateSkillDefinition("S_Charge", 204, "1", 308, "{1}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_CriticalHeal", 101, "8", 102, "{BaseHp,10}"));
        source.unitDataConfig.skillIds = "{S_Charge,S_CriticalHeal}";
        source.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, anchor);

        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);
        Assert.IsTrue(source.IsFixedCharging);

        InvokePrivate(manager, "InvokeUnitTrigger", source, 8, anchor, 10f, -1);

        Assert.AreEqual(source.MaxHp, source.CurrentHp);
        Assert.IsTrue(source.IsFixedCharging);
    }

    [Test]
    public void FixedCharge_AllowsIndependentKillResultBranch()
    {
        SkillRuntimeManager manager = CreateManager();
        SetField(typeof(SkillRuntimeManager), manager, "battleActive", true);

        UnitLogic source = CreateBattlefieldUnit("Source", UnitFaction.Player, Vector2.zero);
        UnitLogic anchor = CreateBattlefieldUnit("Anchor", UnitFaction.Enemy, new Vector2(2f, 0f));
        RegisterDefinition(manager, CreateSkillDefinition("S_Charge", 204, "1", 308, "{1}"));
        RegisterDefinition(manager, CreateSkillDefinition("S_KillHeal", 101, "6", 102, "{BaseHp,10}"));
        source.unitDataConfig.skillIds = "{S_Charge,S_KillHeal}";
        source.ReceiveDamage(10f, 0f, 0f, AttackDamageTrack.Fire, anchor);

        InvokePrivate(manager, "InvokeUnitTrigger", source, 1, null, -1f, -1);
        Assert.IsTrue(source.IsFixedCharging);

        InvokePrivate(manager, "InvokeUnitTrigger", source, 6, anchor, -1f, -1);

        Assert.AreEqual(source.MaxHp, source.CurrentHp);
        Assert.IsTrue(source.IsFixedCharging);
    }

    private SkillRuntimeManager CreateManager()
    {
        GridManager gridManager = GridManager.Instance;
        if (gridManager == null)
        {
            GameObject gridObject = new GameObject("Skill Chain Test Grid");
            createdObjects.Add(gridObject);
            gridManager = gridObject.AddComponent<GridManager>();
        }
        else
        {
            borrowedGridManager = gridManager;
            borrowedBattlefieldContainer = gridManager.battlefieldContainer;
        }

        GameObject battlefieldObject = new GameObject("Skill Chain Test Battlefield");
        createdObjects.Add(battlefieldObject);
        battlefieldContainer = battlefieldObject.transform;
        gridManager.battlefieldContainer = battlefieldContainer;

        GameObject managerObject = new GameObject("Skill Chain Test Manager");
        createdObjects.Add(managerObject);
        return managerObject.AddComponent<SkillRuntimeManager>();
    }

    private UnitLogic CreateBattlefieldUnit(string unitName, UnitFaction faction, Vector2 position)
    {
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
        data.moveSpeed = 1f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        unit.transform.SetParent(battlefieldContainer, false);
        unit.transform.localPosition = new Vector3(position.x, position.y, 0f);
        unit.SetGridPosition(Vector2Int.RoundToInt(position));
        unit.SetCombatEnabled(true);
        return unit;
    }

    private object CreateSkillDefinition(string skillId, int targetType, string triggerType, int effectType, string effectParams)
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

    private void RegisterDefinition(SkillRuntimeManager manager, object definition)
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
