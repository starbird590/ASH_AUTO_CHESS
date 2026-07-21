using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class KillStackRuntimeTests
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
    public void KillStack_UsesBaseStatsCapsAtMaxStacksAndCleansUpAfterBattle()
    {
        GameObject managerObject = new GameObject("Kill Stack Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        UnitLogic enemy = CreateUnit("Enemy", UnitFaction.Enemy, 1, 1);
        object skill = CreateSkillDefinition("S00801", "0.10,0.20,3");

        for (int i = 0; i < 4; i++)
        {
            InvokePrivate(manager, "ApplyKillStack", skill, player, enemy);
        }

        Assert.AreEqual(20, player.fireDamage);
        Assert.AreEqual(16, player.bayonetDamage);

        InvokePrivate(manager, "CleanupKillStackEffects");

        Assert.AreEqual(15, player.fireDamage);
        Assert.AreEqual(10, player.bayonetDamage);
    }

    [Test]
    public void KillStack_UsesTheActualHostileKillerRegardlessOfFaction()
    {
        GameObject managerObject = new GameObject("Kill Stack Faction Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic enemyKiller = CreateUnit("Enemy Killer", UnitFaction.Enemy, 15, 10);
        UnitLogic playerVictim = CreateUnit("Player Victim", UnitFaction.Player, 1, 1);
        UnitLogic alliedVictim = CreateUnit("Allied Victim", UnitFaction.Enemy, 1, 1);
        object skill = CreateSkillDefinition("S00801", "0.10,0.20,3");

        InvokePrivate(manager, "ApplyKillStack", skill, enemyKiller, playerVictim);
        InvokePrivate(manager, "ApplyKillStack", skill, enemyKiller, alliedVictim);

        Assert.AreEqual(17, enemyKiller.fireDamage);
        Assert.AreEqual(12, enemyKiller.bayonetDamage);
    }

    [Test]
    public void KillStack_MultiplierPercentCompoundsStacksBeforeTheSkillBoundary()
    {
        GameObject managerObject = new GameObject("Kill Stack Multiplier Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 100, 100);
        UnitLogic enemy = CreateUnit("Enemy", UnitFaction.Enemy, 1, 1);
        object skill = CreateSkillDefinition("S_MULT", "0.04,0.04,4,MultiplierPercent");

        for (int i = 0; i < 4; i++)
        {
            InvokePrivate(manager, "ApplyKillStack", skill, player, enemy);
        }

        Assert.AreEqual(117, player.fireDamage);
        Assert.AreEqual(117, player.bayonetDamage);
    }

    [Test]
    public void AttributeModifier_ReappliesByIdentityCapsStacksAndRebuildsAfterExpiry()
    {
        GameObject managerObject = new GameObject("Attribute Modifier Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        object skill = CreateSkillDefinition("S_HP", "BaseHp,0.10,1,BasePercent,2");
        List<UnitLogic> targets = new List<UnitLogic> { player };
        object sourceMode = GetNestedEnumValue("FormulaContextMode", "Source");

        InvokePrivate(manager, "ApplyAttributeModifier", skill, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyAttributeModifier", skill, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyAttributeModifier", skill, player, targets, sourceMode);

        Assert.AreEqual(120, player.maxHp);
        Assert.AreEqual(120, player.currentHp);

        InvokePrivate(manager, "TickTimedRuntimeEffects", 1.1f);

        Assert.AreEqual(100, player.maxHp);
        Assert.AreEqual(100, player.currentHp);
    }

    [Test]
    public void NegativeMaxHpModifier_ExpiryRestoresTheCapWithoutHealing()
    {
        GameObject managerObject = new GameObject("Negative Max HP Expiry Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        player.SetCurrentHp(40);
        object skill = CreateSkillDefinition("S_HP_DOWN", "BaseHp,-50,1,Flat,1");
        List<UnitLogic> targets = new List<UnitLogic> { player };
        object sourceMode = GetNestedEnumValue("FormulaContextMode", "Source");

        InvokePrivate(manager, "ApplyAttributeModifier", skill, player, targets, sourceMode);

        Assert.AreEqual(50, player.maxHp);
        Assert.AreEqual(40, player.currentHp);

        InvokePrivate(manager, "TickTimedRuntimeEffects", 1.1f);

        Assert.AreEqual(100, player.maxHp);
        Assert.AreEqual(40, player.currentHp);
    }

    [Test]
    public void AttributeModifier_ReapplicationKeepsTheOriginalSkillOrder()
    {
        GameObject managerObject = new GameObject("Attribute Order Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        object additiveSkill = CreateSkillDefinition("S_ADD", "BaseHp,10,1,Flat,1");
        object multiplierSkill = CreateSkillDefinition("S_MULTIPLY", "BaseHp,0.5,5,MultiplierPercent,1");
        List<UnitLogic> targets = new List<UnitLogic> { player };
        object sourceMode = GetNestedEnumValue("FormulaContextMode", "Source");

        InvokePrivate(manager, "ApplyAttributeModifier", additiveSkill, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyAttributeModifier", multiplierSkill, player, targets, sourceMode);
        Assert.AreEqual(165, player.maxHp);

        InvokePrivate(manager, "TickTimedRuntimeEffects", 1.1f);
        Assert.AreEqual(150, player.maxHp);

        InvokePrivate(manager, "ApplyAttributeModifier", additiveSkill, player, targets, sourceMode);
        Assert.AreEqual(165, player.maxHp);
    }

    [Test]
    public void ArmorBreak_IsAStackedSnapshotThatCanCrossTheOrdinaryArmorFloor()
    {
        GameObject managerObject = new GameObject("Armor Break Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        UnitLogic enemy = CreateUnit("Enemy", UnitFaction.Enemy, 1, 1);
        enemy.armor = 20;
        object skill = CreateSkillDefinition("S_BREAK", "BaseArmor,12.4,1,2");
        List<UnitLogic> targets = new List<UnitLogic> { enemy };
        object sourceMode = GetNestedEnumValue("FormulaContextMode", "Source");

        InvokePrivate(manager, "ApplyArmorBreak", skill, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyArmorBreak", skill, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyArmorBreak", skill, player, targets, sourceMode);

        Assert.AreEqual(-5, enemy.armor);

        InvokePrivate(manager, "TickTimedRuntimeEffects", 1.1f);

        Assert.AreEqual(20, enemy.armor);
    }

    [Test]
    public void ArmorBreak_DifferentEffectsUnderTheSameSkillIdStackIndependently()
    {
        GameObject managerObject = new GameObject("Armor Break Identity Test Manager");
        createdObjects.Add(managerObject);
        SkillRuntimeManager manager = managerObject.AddComponent<SkillRuntimeManager>();
        UnitLogic player = CreateUnit("Player", UnitFaction.Player, 15, 10);
        UnitLogic enemy = CreateUnit("Enemy", UnitFaction.Enemy, 1, 1);
        enemy.armor = 20;
        object firstEffect = CreateSkillDefinition("S_BREAK_MULTI", "BaseArmor,5,1,1", "effect-1");
        object secondEffect = CreateSkillDefinition("S_BREAK_MULTI", "BaseArmor,5,1,1", "effect-2");
        List<UnitLogic> targets = new List<UnitLogic> { enemy };
        object sourceMode = GetNestedEnumValue("FormulaContextMode", "Source");

        InvokePrivate(manager, "ApplyArmorBreak", firstEffect, player, targets, sourceMode);
        InvokePrivate(manager, "ApplyArmorBreak", secondEffect, player, targets, sourceMode);

        Assert.AreEqual(10, enemy.armor);
    }

    private static object GetNestedEnumValue(string typeName, string valueName)
    {
        System.Type nestedType = typeof(SkillRuntimeManager).GetNestedType(typeName, BindingFlags.NonPublic);
        Assert.IsNotNull(nestedType, typeName + " was not found.");
        return System.Enum.Parse(nestedType, valueName);
    }

    private UnitLogic CreateUnit(string unitName, UnitFaction faction, int fireDamage, int bayonetDamage)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = unitName;
        data.baseHp = 100;
        data.fireDamage = fireDamage;
        data.bayonetDamage = bayonetDamage;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.bayonetSpeed = 1f;
        data.ammo = 10;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        return unit;
    }

    private object CreateSkillDefinition(string skillId, string effectParams, string effectId = null)
    {
        System.Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        object definition = System.Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
        SetField(definitionType, definition, "EffectId", effectId);
        SetField(definitionType, definition, "EffectParams", effectParams);
        return definition;
    }

    private static object InvokePrivate(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }

    private static void SetField(System.Type type, object instance, string fieldName, object value)
    {
        FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        field.SetValue(instance, value);
    }
}
