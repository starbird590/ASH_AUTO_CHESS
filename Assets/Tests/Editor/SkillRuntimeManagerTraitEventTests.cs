using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEngine;

public sealed class SkillRuntimeManagerTraitEventTests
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
    public void FireTraitCounter_TracksEachSourceAndSkillSeparately()
    {
        object firstArtillery = CreateUnit("First Artillery", "Player", 10, 0);
        object secondArtillery = CreateUnit("Second Artillery", "Player", 10, 0);
        object runtime = CreateTraitRuntime();
        object artillerySkill = CreateSkillDefinition("S00201", 201, "{5,3}", 201, "{1.3*FireDamage}");
        object anotherSkill = CreateSkillDefinition("S00202", 201, "{5,3}", 201, "{1.5*FireDamage}");

        Assert.AreEqual(1, IncrementEventCount(runtime, artillerySkill, 5, firstArtillery));
        Assert.AreEqual(2, IncrementEventCount(runtime, artillerySkill, 5, firstArtillery));
        Assert.AreEqual(1, IncrementEventCount(runtime, artillerySkill, 5, secondArtillery));
        Assert.AreEqual(3, IncrementEventCount(runtime, artillerySkill, 5, firstArtillery));
        Assert.AreEqual(1, IncrementEventCount(runtime, anotherSkill, 5, firstArtillery));
        Assert.AreEqual(1, IncrementEventCount(runtime, artillerySkill, 7, firstArtillery));
        Assert.AreEqual(1, IncrementEventCount(runtime, artillerySkill, 14, firstArtillery));
        Assert.AreEqual(2, IncrementEventCount(runtime, artillerySkill, 14, firstArtillery));
    }

    [Test]
    public void CurrentAttackTargetSkill_DamagesOnlyTheEnemyPassedByTheAttackEvent()
    {
        GameObject managerObject = new GameObject("Skill Runtime Test Manager");
        createdObjects.Add(managerObject);
        object manager = managerObject.AddComponent(GetProjectType("SkillRuntimeManager"));
        object artillery = CreateUnit("Artillery", "Player", 10, 0);
        object enemy = CreateUnit("Enemy", "Enemy", 0, 0);
        object friendly = CreateUnit("Friendly", "Player", 0, 0);
        object skill = CreateSkillDefinition("S00201", 201, "{5,3}", 201, "{1.3*FireDamage}");
        int enemyHpBefore = GetCurrentHp(enemy);
        int friendlyHpBefore = GetCurrentHp(friendly);

        InvokePrivate(manager, "InvokeSkill", skill, artillery, enemy, -1f);

        Assert.Less(GetCurrentHp(enemy), enemyHpBefore);
        Assert.AreEqual(friendlyHpBefore, GetCurrentHp(friendly));
    }

    [Test]
    public void SummonedUnit_CanRunItsOwnSkillsButCannotQualifyForTraitSkills()
    {
        GameObject managerObject = new GameObject("Summon Isolation Test Manager");
        createdObjects.Add(managerObject);
        object manager = managerObject.AddComponent(GetProjectType("SkillRuntimeManager"));
        UnitLogic summonedUnit = (UnitLogic)CreateUnit("Summoned Unit", "Player", 10, 10);
        summonedUnit.SetGridPosition(new Vector2Int(2, 2));
        GridManager gridManager = GridManager.Instance;
        if (gridManager != null && gridManager.battlefieldContainer != null)
        {
            summonedUnit.transform.SetParent(gridManager.battlefieldContainer, false);
        }

        Assert.IsTrue((bool)InvokePrivate(manager, "IsUsableSkillSource", summonedUnit));
        Assert.IsTrue((bool)InvokePrivate(manager, "IsUsableTraitQualifier", summonedUnit));

        summonedUnit.SetSummoned(true);

        Assert.IsTrue((bool)InvokePrivate(manager, "IsUsableSkillSource", summonedUnit));
        Assert.IsFalse((bool)InvokePrivate(manager, "IsUsableTraitQualifier", summonedUnit));
    }

    [Test]
    public void SkillTable_UsesExplicitCalculationModesForAttributeAndKillStackEffects()
    {
        string[] expectedRows =
        {
            "S_0010101,103,1,101,\"{BaseHp,0.1,-1,BasePercent}\"",
            "S_0080101,102,1,101,\"{FireRate,0.1,-1,BasePercent}\"",
            "S_0040101,103,6,300,\"{KillStack,0.04,0.04,4,BasePercent}\""
        };
        string csv = File.ReadAllText(
            Path.Combine(Application.dataPath, "Data", "SkillTable.csv"),
            Encoding.GetEncoding(936));

        for (int i = 0; i < expectedRows.Length; i++)
        {
            StringAssert.Contains(expectedRows[i], csv);
        }
    }

    private object CreateUnit(string unitName, string factionName, int fireDamage, int bayonetDamage)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        Type unitType = GetProjectType("UnitLogic");
        object unit = unitObject.AddComponent(unitType);
        Type dataType = GetProjectType("UnitLogicDataSO");
        object data = ScriptableObject.CreateInstance(dataType);
        createdObjects.Add((UnityEngine.Object)data);
        SetField(dataType, data, "chessName", unitName);
        SetField(dataType, data, "baseHp", 100);
        SetField(dataType, data, "baseArmor", 0);
        SetField(dataType, data, "bayonetArmor", 0);
        SetField(dataType, data, "fireDamage", fireDamage);
        SetField(dataType, data, "bayonetDamage", bayonetDamage);
        SetField(dataType, data, "fireRate", 1f);
        SetField(dataType, data, "bayonetSpeed", 1f);
        SetField(dataType, data, "ammo", 10);
        Type factionType = GetProjectType("UnitFaction");
        Type traitType = GetProjectType("TraitSO");
        Type traitListType = typeof(List<>).MakeGenericType(traitType);
        object traits = Activator.CreateInstance(traitListType);
        object faction = Enum.Parse(factionType, factionName);
        InvokePublic(unit, "InitializeFromConfig", data, faction, traits);
        return unit;
    }

    private object CreateTraitRuntime()
    {
        Type definitionType = GetSkillDefinitionType();
        Type runtimeType = GetProjectType("SkillRuntimeManager").GetNestedType("TraitSkillRuntime", BindingFlags.NonPublic);
        Type definitionListType = typeof(List<>).MakeGenericType(definitionType);
        object definitions = Activator.CreateInstance(definitionListType);
        ConstructorInfo constructor = runtimeType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { GetProjectType("ActiveTraitTierModel"), definitionListType },
            null);

        Assert.IsNotNull(constructor);
        return constructor.Invoke(new[] { null, definitions });
    }

    private object CreateSkillDefinition(string skillId, int targetType, string triggerType, int effectType, string effectParams)
    {
        Type definitionType = GetSkillDefinitionType();
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definitionType, definition, "SkillID", skillId);
        SetField(definitionType, definition, "TargetType", targetType);
        SetField(definitionType, definition, "TriggerType", triggerType);
        SetField(definitionType, definition, "EffectType", effectType);
        SetField(definitionType, definition, "EffectParams", effectParams);
        return definition;
    }

    private int IncrementEventCount(object runtime, object skill, int triggerType, object source)
    {
        return (int)InvokePrivate(runtime, "IncrementEventCount", skill, triggerType, source);
    }

    private int GetCurrentHp(object unit)
    {
        return (int)unit.GetType().GetProperty("CurrentHp", BindingFlags.Instance | BindingFlags.Public).GetValue(unit, null);
    }

    private object InvokePrivate(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }

    private object InvokePublic(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.Public);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }

    private Type GetProjectType(string typeName)
    {
        Type type = Type.GetType(typeName + ", Assembly-CSharp");
        Assert.IsNotNull(type, typeName + " was not found in Assembly-CSharp.");
        return type;
    }

    private Type GetSkillDefinitionType()
    {
        Type definitionType = GetProjectType("SkillRuntimeManager").GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        Assert.IsNotNull(definitionType);
        return definitionType;
    }

    private void SetField(Type type, object instance, string fieldName, object value)
    {
        FieldInfo field = type.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        field.SetValue(instance, value);
    }
}
