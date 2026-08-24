using System;
using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class SkillRuntimeDebugLogTests
{
    private GameObject managerObject;
    private SkillRuntimeManager manager;

    [SetUp]
    public void SetUp()
    {
        managerObject = new GameObject("Skill Runtime Debug Log Test Manager");
        manager = managerObject.AddComponent<SkillRuntimeManager>();
    }

    [TearDown]
    public void TearDown()
    {
        if (managerObject != null)
        {
            UnityEngine.Object.DestroyImmediate(managerObject);
        }
    }

    [TestCase(true, false, "技能生效")]
    [TestCase(true, true, "技能部分生效")]
    [TestCase(false, true, "技能未生效")]
    public void EmitSkillDebugTrace_UsesExpectedSummaryStatus(bool addSuccess, bool addFailure, string expectedStatus)
    {
        object skill = CreateSkillDefinition("S_DEBUG_01", 101, "1", 101, "{Armor,5,-1,Flat}");
        object branch = CreateBranch(skill);
        object trace = CreateTrace(branch);

        if (addSuccess)
        {
            Invoke(trace, "AddOutcome", true, skill, "护甲 10 → 15");
        }

        if (addFailure)
        {
            Invoke(trace, "AddOutcome", false, skill, "没有合法目标");
        }

        LogAssert.Expect(
            LogType.Log,
            new Regex("\\[" + expectedStatus + "\\].*S_DEBUG_01.*战斗开始触发", RegexOptions.Singleline));
        Invoke(manager, "EmitSkillDebugTrace", trace);
    }

    [Test]
    public void BattleEndGoldReward_KeepsDebugSourceMetadataWithoutChangingResolvedReward()
    {
        BattleEndGoldReward reward = new BattleEndGoldReward(
            "测试奖励",
            BattleEndGoldTrigger.Victory,
            3,
            "S_GOLD_01",
            "A1011");

        BattleRewardEntry[] resolved = BattleEndGoldRewardResolver.Resolve(true, new[] { reward });

        Assert.AreEqual("S_GOLD_01", reward.SkillId);
        Assert.AreEqual("A1011", reward.SourceChessId);
        Assert.AreEqual(1, resolved.Length);
        Assert.AreEqual("测试奖励", resolved[0].Label);
        Assert.AreEqual(3, resolved[0].Amount);
    }

    private object CreateSkillDefinition(string skillId, int targetType, string triggerType, int effectType, string effectParams)
    {
        Type definitionType = typeof(SkillRuntimeManager).GetNestedType("SkillDefinition", BindingFlags.NonPublic);
        Assert.IsNotNull(definitionType);
        object definition = Activator.CreateInstance(definitionType, true);
        SetField(definition, "SkillID", skillId);
        SetField(definition, "TargetType", targetType);
        SetField(definition, "TriggerType", triggerType);
        SetField(definition, "EffectType", effectType);
        SetField(definition, "EffectParams", effectParams);
        return definition;
    }

    private object CreateBranch(object skill)
    {
        Type branchType = typeof(SkillRuntimeManager).GetNestedType("SkillTriggerBranch", BindingFlags.NonPublic);
        Assert.IsNotNull(branchType);
        object branch = Activator.CreateInstance(
            branchType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new object[] { "DebugBranch", "1", 1 },
            null);
        FieldInfo effectsField = branchType.GetField("Effects", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(effectsField);
        ((IList)effectsField.GetValue(branch)).Add(skill);
        return branch;
    }

    private object CreateTrace(object branch)
    {
        Type traceType = typeof(SkillRuntimeManager).GetNestedType("SkillDebugTrace", BindingFlags.NonPublic);
        Type branchType = typeof(SkillRuntimeManager).GetNestedType("SkillTriggerBranch", BindingFlags.NonPublic);
        Type traitRuntimeType = typeof(SkillRuntimeManager).GetNestedType("TraitSkillRuntime", BindingFlags.NonPublic);
        Assert.IsNotNull(traceType);
        ConstructorInfo constructor = traceType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new[] { branchType, typeof(UnitLogic), typeof(UnitLogic), traitRuntimeType, typeof(float), typeof(string) },
            null);
        Assert.IsNotNull(constructor);
        return constructor.Invoke(new object[] { branch, null, null, null, 1.25f, string.Empty });
    }

    private static object Invoke(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }

    private static void SetField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        field.SetValue(target, value);
    }
}
