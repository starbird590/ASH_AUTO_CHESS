using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public enum BattleEndGoldTrigger
{
    BattleEnd = 9,
    Victory = 10,
    Defeat = 11
}

public sealed class BattleEndGoldReward
{
    public string Label { get; private set; }
    public BattleEndGoldTrigger Trigger { get; private set; }
    public int Amount { get; private set; }

    public BattleEndGoldReward(string label, BattleEndGoldTrigger trigger, int amount)
    {
        Label = string.IsNullOrWhiteSpace(label) ? "战后金币奖励" : label;
        Trigger = trigger;
        Amount = amount;
    }
}

public sealed class BattleRewardEntry
{
    public string Label { get; private set; }
    public int Amount { get; private set; }

    public BattleRewardEntry(string label, int amount)
    {
        Label = string.IsNullOrWhiteSpace(label) ? "奖励" : label;
        Amount = amount;
    }
}

public static class BattleEndGoldRewardResolver
{
    public static BattleRewardEntry[] Resolve(bool victory, IEnumerable<BattleEndGoldReward> rewards)
    {
        List<BattleRewardEntry> result = new List<BattleRewardEntry>();
        if (rewards == null)
        {
            return result.ToArray();
        }

        foreach (BattleEndGoldReward reward in rewards)
        {
            if (reward == null || reward.Amount <= 0 || !MatchesBattleResult(reward.Trigger, victory))
            {
                continue;
            }

            result.Add(new BattleRewardEntry(reward.Label, reward.Amount));
        }

        return result.ToArray();
    }

    private static bool MatchesBattleResult(BattleEndGoldTrigger trigger, bool victory)
    {
        return trigger == BattleEndGoldTrigger.BattleEnd
            || (trigger == BattleEndGoldTrigger.Victory && victory)
            || (trigger == BattleEndGoldTrigger.Defeat && !victory);
    }
}

public sealed class SkillRuntimeManager : MonoBehaviour
{
    private const int TargetSelf = 101;
    private const int TargetAllDeployed = 102;
    private const int TargetSameTraitAllies = 103;
    private const int TargetAllSummons = 104;
    private const int TargetAllOwned = 105;
    private const int TargetPlayerFunds = 106;
    private const int TargetNearbyAllies = 111;
    private const int TargetNearestAlly = 121;
    private const int TargetRandomAlly = 131;
    private const int TargetCurrentAttackTarget = 201;
    private const int TargetAllEnemies = 202;
    private const int TargetAllUnits = 301;

    private const int TriggerBattleStart = 1;
    private const int TriggerPeriodic = 2;
    private const int TriggerDeath = 3;
    private const int TriggerDamaged = 4;
    private const int TriggerEveryNFire = 5;
    private const int TriggerKill = 6;
    private const int TriggerEveryNBayonet = 7;
    private const int TriggerCriticalAttack = 8;
    private const int TriggerBattleEnd = 9;
    private const int TriggerVictory = 10;
    private const int TriggerDefeat = 11;
    private const int TriggerPassive = 12;
    private const int TriggerContactEnemy = 13;

    private const int EffectModifyAttribute = 101;
    private const int EffectRecoverResource = 102;
    private const int EffectFireDamage = 201;
    private const int EffectBayonetDamage = 202;
    private const int EffectCustomMechanism = 300;
    private const int EffectFollowupProjectile = 304;

    private const int MaxSkillChainDepth = 16;

    private enum FormulaContextMode
    {
        Source,
        Target
    }

    private static SkillRuntimeManager instance;

    public static SkillRuntimeManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<SkillRuntimeManager>();
                if (instance == null)
                {
                    GameObject managerObject = new GameObject("SkillRuntimeManager");
                    instance = managerObject.AddComponent<SkillRuntimeManager>();
                }
            }

            return instance;
        }
    }

    public static bool HasInstance => instance != null;

    [Header("Skill Table Sources")]
    [SerializeField] private TextAsset skillTableCsv;
    [SerializeField] private string skillTableCsvAssetPath = "Assets/Data/SkillTable.csv";
    [SerializeField] private string skillTableCsvResourcePath = "Data/SkillTable";
    [SerializeField] private string skillAssetResourcesPath = "Skills";
    [SerializeField] private List<SkillDataSO> globalSkillAssets = new List<SkillDataSO>();

    private readonly Dictionary<string, List<SkillDefinition>> skillDefinitionsById = new Dictionary<string, List<SkillDefinition>>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<UnitLogic, UnitSkillRuntime> runtimeByUnit = new Dictionary<UnitLogic, UnitSkillRuntime>();
    private readonly List<UnitLogic> scratchUnits = new List<UnitLogic>();
    private readonly List<UnitLogic> scratchTargets = new List<UnitLogic>();
    private readonly List<UnitLogic> scratchStatRebuildTargets = new List<UnitLogic>();
    private readonly List<string> scratchStatRebuildNames = new List<string>();
    private readonly List<UnitSkillRuntime> scratchRuntimeBooks = new List<UnitSkillRuntime>();
    private readonly List<TraitSkillRuntime> traitSkillRuntimes = new List<TraitSkillRuntime>();
    private readonly List<UnitLogic> summonedUnits = new List<UnitLogic>();
    private readonly List<ActiveStatModifier> activeStatModifiers = new List<ActiveStatModifier>();
    private readonly List<ActiveArmorBreak> activeArmorBreaks = new List<ActiveArmorBreak>();
    private readonly List<ActiveShield> activeShields = new List<ActiveShield>();
    private readonly Dictionary<UnitLogic, Dictionary<string, float>> battleBaseStatsByUnit = new Dictionary<UnitLogic, Dictionary<string, float>>();
    private readonly Dictionary<string, int> statSkillOrderBySourceKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private readonly List<BattleEndGoldReward> battleEndGoldRewards = new List<BattleEndGoldReward>();
    private readonly Dictionary<UnitLogic, Dictionary<string, KillStackRuntime>> killStackRuntimesByUnit = new Dictionary<UnitLogic, Dictionary<string, KillStackRuntime>>();
    private readonly SummonTriggerLedger summonTriggerLedger = new SummonTriggerLedger();
    private readonly ReviveChargeLedger reviveChargeLedger = new ReviveChargeLedger();
    private readonly HashSet<UnitLogic> selfDestructTriggeredUnits = new HashSet<UnitLogic>();
    private readonly HashSet<string> warnedMissingSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedUnsupportedEffects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidKillStackConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidSummonConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidBattleEndGoldConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidPlayerFundsTargetConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidDistanceAttackConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidReviveConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidSelfDestructConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidTemporaryShieldConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidAttributeConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidArmorBreakConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedTraitTiersWithoutSkill = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedDuplicateTraitSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private bool definitionsLoaded;
    private bool battleActive;
    private bool battleStartQueued;
    private bool battleEndGoldRewardsCollected;
    private int battleStartDelayFrames;
    private int resolvingDepth;
    private int nextStatModifierOrder;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        UnitLogic.UnitDamaged += NotifyUnitDamaged;
        UnitLogic.UnitDied += NotifyUnitDied;
        UnitLogic.UnitKilled += NotifyUnitKilled;
        UnitLogic.FireAttackPerformed += NotifyFireAttack;
        UnitLogic.BayonetAttackPerformed += NotifyBayonetAttack;
        UnitLogic.CriticalAttackResolved += NotifyCriticalAttack;
        UnitLogic.HostileContacted += NotifyHostileContact;
    }

    private void OnDisable()
    {
        UnitLogic.UnitDamaged -= NotifyUnitDamaged;
        UnitLogic.UnitDied -= NotifyUnitDied;
        UnitLogic.UnitKilled -= NotifyUnitKilled;
        UnitLogic.FireAttackPerformed -= NotifyFireAttack;
        UnitLogic.BayonetAttackPerformed -= NotifyBayonetAttack;
        UnitLogic.CriticalAttackResolved -= NotifyCriticalAttack;
        UnitLogic.HostileContacted -= NotifyHostileContact;
    }

    private void Update()
    {
        if (battleStartQueued)
        {
            if (battleStartDelayFrames > 0)
            {
                battleStartDelayFrames--;
            }
            else
            {
                HandleBattleStarted();
            }
        }

        if (!battleActive)
        {
            return;
        }

        TickPeriodicSkills(Time.deltaTime);
        TickTimedRuntimeEffects(Time.deltaTime);
    }

    public void QueueBattleStart()
    {
        battleStartQueued = true;
        battleStartDelayFrames = 1;
    }

    public void HandleBattleStarted()
    {
        battleStartQueued = false;
        summonTriggerLedger.Clear();
        CleanupKillStackEffects();
        CleanupDistanceAttackAmplifiers();
        CleanupRuntimeEffects();
        reviveChargeLedger.Clear();
        selfDestructTriggeredUnits.Clear();
        runtimeByUnit.Clear();
        summonedUnits.Clear();
        battleBaseStatsByUnit.Clear();
        statSkillOrderBySourceKey.Clear();
        nextStatModifierOrder = 0;
        battleEndGoldRewards.Clear();
        battleEndGoldRewardsCollected = false;
        warnedMissingSkillIds.Clear();
        warnedUnsupportedEffects.Clear();
        warnedInvalidKillStackConfigs.Clear();
        warnedInvalidSummonConfigs.Clear();
        warnedInvalidBattleEndGoldConfigs.Clear();
        warnedInvalidPlayerFundsTargetConfigs.Clear();
        warnedInvalidDistanceAttackConfigs.Clear();
        warnedInvalidReviveConfigs.Clear();
        warnedInvalidSelfDestructConfigs.Clear();
        warnedInvalidTemporaryShieldConfigs.Clear();
        warnedInvalidAttributeConfigs.Clear();
        warnedInvalidArmorBreakConfigs.Clear();
        warnedTraitTiersWithoutSkill.Clear();
        warnedDuplicateTraitSkillIds.Clear();
        EnsureDefinitionsLoaded();
        battleActive = true;

        CollectActiveBattleUnits(scratchUnits);
        for (int i = 0; i < scratchUnits.Count; i++)
        {
            UnitLogic unit = scratchUnits[i];
            if (unit == null)
            {
                continue;
            }

            unit.SetSummoned(false);
            EnsureRuntimeBook(unit);
        }

        BuildTraitSkillRuntimes();
        CaptureBattleEndGoldRewards();
        for (int resolutionPhase = 0; resolutionPhase <= 1; resolutionPhase++)
        {
            InvokeTraitTrigger(TriggerBattleStart, null, resolutionPhase);
            InvokeTraitTrigger(TriggerPassive, null, resolutionPhase);

            for (int i = 0; i < scratchUnits.Count; i++)
            {
                InvokeUnitTrigger(scratchUnits[i], TriggerBattleStart, null, -1f, resolutionPhase);
                InvokeUnitTrigger(scratchUnits[i], TriggerPassive, null, -1f, resolutionPhase);
            }
        }
    }

    public void HandleBattleEnded()
    {
        battleStartQueued = false;
        battleActive = false;
        summonTriggerLedger.Clear();
        CleanupKillStackEffects();
        CleanupDistanceAttackAmplifiers();
        CleanupRuntimeEffects();
        reviveChargeLedger.Clear();
        selfDestructTriggeredUnits.Clear();
        ClearSummonedUnits();
        runtimeByUnit.Clear();
        traitSkillRuntimes.Clear();
        battleBaseStatsByUnit.Clear();
        battleEndGoldRewards.Clear();
    }

    public BattleRewardEntry[] CollectBattleEndGoldRewards(bool victory)
    {
        if (battleEndGoldRewardsCollected)
        {
            return new BattleRewardEntry[0];
        }

        battleEndGoldRewardsCollected = true;
        return BattleEndGoldRewardResolver.Resolve(victory, battleEndGoldRewards);
    }

    private void CaptureBattleEndGoldRewards()
    {
        for (int i = 0; i < scratchUnits.Count; i++)
        {
            UnitLogic unit = scratchUnits[i];
            if (unit == null || !runtimeByUnit.TryGetValue(unit, out UnitSkillRuntime runtime))
            {
                continue;
            }

            for (int skillIndex = 0; skillIndex < runtime.SkillDefinitions.Count; skillIndex++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[skillIndex];
                if (!IsBattleEndGoldTrigger(skill))
                {
                    continue;
                }

                if (unit.faction != UnitFaction.Player)
                {
                    WarnInvalidBattleEndGoldConfigOnce(skill, unit.GetDisplayName(), "only player deployment units may grant funds.");
                    continue;
                }

                if (unit.IsSummoned || !IsBattlefieldUnit(unit))
                {
                    continue;
                }

                TryAddBattleEndGoldReward(skill, unit.GetDisplayName());
            }
        }

        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || runtime.SkillDefinitions.Count == 0)
            {
                continue;
            }

            bool isPlayerTrait = false;
            for (int unitIndex = 0; unitIndex < runtime.QualifyingUnits.Count; unitIndex++)
            {
                UnitLogic unit = runtime.QualifyingUnits[unitIndex];
                if (unit != null && unit.faction == UnitFaction.Player)
                {
                    isPlayerTrait = true;
                    break;
                }
            }

            string sourceLabel = GetTraitBattleEndGoldSourceLabel(runtime);
            for (int skillIndex = 0; skillIndex < runtime.SkillDefinitions.Count; skillIndex++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[skillIndex];
                if (!IsBattleEndGoldTrigger(skill))
                {
                    continue;
                }

                if (!isPlayerTrait)
                {
                    WarnInvalidBattleEndGoldConfigOnce(skill, sourceLabel, "only player trait tiers may grant funds.");
                    continue;
                }

                TryAddBattleEndGoldReward(skill, sourceLabel);
            }
        }
    }

    private void TryAddBattleEndGoldReward(SkillDefinition skill, string sourceLabel)
    {
        if (skill == null || skill.EffectType != EffectCustomMechanism)
        {
            WarnInvalidBattleEndGoldConfigOnce(skill, sourceLabel, "requires EffectType 300 with {GrantFunds,Amount}.");
            return;
        }

        if (skill.TargetType != TargetPlayerFunds)
        {
            WarnInvalidBattleEndGoldConfigOnce(skill, sourceLabel, "requires TargetType 106 (player funds).");
            return;
        }

        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count != 2 || NormalizeKey(parts[0]) != "grantfunds")
        {
            WarnInvalidBattleEndGoldConfigOnce(skill, sourceLabel, "requires {GrantFunds,Amount}.");
            return;
        }

        if (!int.TryParse(CleanCell(parts[1]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) || amount <= 0)
        {
            WarnInvalidBattleEndGoldConfigOnce(skill, sourceLabel, "requires a positive integer Amount.");
            return;
        }

        BattleEndGoldTrigger trigger = (BattleEndGoldTrigger)ReadTriggerKind(skill);
        string label = sourceLabel + "｜" + GetBattleEndGoldTriggerLabel(trigger);
        battleEndGoldRewards.Add(new BattleEndGoldReward(label, trigger, amount));
    }

    private bool IsBattleEndGoldTrigger(SkillDefinition skill)
    {
        int trigger = ReadTriggerKind(skill);
        return trigger == TriggerBattleEnd || trigger == TriggerVictory || trigger == TriggerDefeat;
    }

    private bool IsGrantFundsMechanism(SkillDefinition skill)
    {
        if (skill == null || skill.EffectType != EffectCustomMechanism)
        {
            return false;
        }

        List<string> parts = SplitTopLevel(skill.EffectParams);
        return parts.Count == 2 && NormalizeKey(parts[0]) == "grantfunds";
    }

    private string GetTraitBattleEndGoldSourceLabel(TraitSkillRuntime runtime)
    {
        TraitSO trait = runtime != null && runtime.ActiveTier != null ? runtime.ActiveTier.Trait : null;
        string traitName = trait == null || string.IsNullOrWhiteSpace(trait.traitName) ? (trait != null ? trait.name : "羁绊") : trait.traitName;
        return traitName + "（羁绊）";
    }

    private string GetBattleEndGoldTriggerLabel(BattleEndGoldTrigger trigger)
    {
        switch (trigger)
        {
            case BattleEndGoldTrigger.Victory:
                return "战斗胜利奖励";
            case BattleEndGoldTrigger.Defeat:
                return "战斗失败奖励";
            default:
                return "战斗结束奖励";
        }
    }

    private void WarnInvalidBattleEndGoldConfigOnce(SkillDefinition skill, string sourceLabel, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed GrantFunds>";
        if (!warnedInvalidBattleEndGoldConfigs.Add(skillId + ":" + message))
        {
            return;
        }

        Debug.LogWarning("[SkillRuntime] Battle-end funds skill " + skillId + " on " + sourceLabel + " " + message);
    }

    private void WarnInvalidPlayerFundsTargetOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed skill>";
        if (!warnedInvalidPlayerFundsTargetConfigs.Add(skillId + ":" + message))
        {
            return;
        }

        Debug.LogWarning("[SkillRuntime] Skill " + skillId + " " + message);
    }

    private void WarnDuplicateTraitSkillIdOnce(string skillId, string warningContext)
    {
        string context = string.IsNullOrWhiteSpace(warningContext) ? "trait tier" : warningContext;
        string key = context + ":" + skillId;
        if (!warnedDuplicateTraitSkillIds.Add(key))
        {
            return;
        }

        Debug.LogWarning("[SkillRuntime] " + context + " repeats SkillID '" + skillId + "'. It will only be applied once.");
    }

    public void RegisterSummonedUnit(UnitLogic unit)
    {
        if (unit == null)
        {
            return;
        }

        AddUniqueUnit(summonedUnits, unit);
        unit.SetSummoned(true);
        if (battleActive)
        {
            EnsureRuntimeBook(unit);
            InvokeUnitTrigger(unit, TriggerPassive, null);
        }
    }

    private void NotifyUnitDamaged(UnitLogic damagedUnit, UnitLogic attacker, int hpDamage, AttackDamageTrack damageTrack)
    {
        if (!battleActive || damagedUnit == null)
        {
            return;
        }

        InvokeUnitTrigger(damagedUnit, TriggerDamaged, attacker);
    }

    private void NotifyUnitDied(UnitLogic deadUnit, UnitLogic attacker)
    {
        if (!battleActive || deadUnit == null)
        {
            return;
        }

        reviveChargeLedger.BeginDeath(deadUnit);
        try
        {
            InvokeUnitTrigger(deadUnit, TriggerDeath, attacker);
            InvokeTraitEventTrigger(TriggerDeath, deadUnit, attacker);
        }
        finally
        {
            reviveChargeLedger.EndDeath(deadUnit);
        }
    }

    private void NotifyHostileContact(UnitLogic source, UnitLogic contactTarget)
    {
        if (!battleActive || source == null || contactTarget == null || !source.IsAlive || !contactTarget.IsAlive)
        {
            return;
        }

        InvokeUnitTrigger(source, TriggerContactEnemy, contactTarget);
        InvokeTraitEventTrigger(TriggerContactEnemy, source, contactTarget);
    }

    private void NotifyUnitKilled(UnitLogic killer, UnitLogic deadUnit)
    {
        if (!battleActive || killer == null || deadUnit == null || killer == deadUnit)
        {
            return;
        }

        InvokeUnitTrigger(killer, TriggerKill, deadUnit);
        InvokeTraitKillTrigger(killer, deadUnit);
    }

    private void NotifyFireAttack(UnitLogic source, UnitLogic attackTarget)
    {
        if (!battleActive || source == null)
        {
            return;
        }

        InvokeCountedTrigger(source, TriggerEveryNFire, attackTarget);
        InvokeTraitCountedTrigger(source, TriggerEveryNFire, attackTarget);
    }

    private void NotifyBayonetAttack(UnitLogic source, UnitLogic attackTarget)
    {
        if (!battleActive || source == null)
        {
            return;
        }

        InvokeCountedTrigger(source, TriggerEveryNBayonet, attackTarget);
        InvokeTraitCountedTrigger(source, TriggerEveryNBayonet, attackTarget);
    }

    private void NotifyCriticalAttack(UnitLogic source, UnitLogic attackTarget, AttackDamageTrack damageTrack, float firepowerAtCriticalHit)
    {
        if (!battleActive || source == null)
        {
            return;
        }

        InvokeUnitTrigger(source, TriggerCriticalAttack, attackTarget, firepowerAtCriticalHit);
        InvokeTraitRepeatableEventTrigger(TriggerCriticalAttack, source, attackTarget, firepowerAtCriticalHit);
    }

    private void EnsureDefinitionsLoaded()
    {
        if (definitionsLoaded)
        {
            return;
        }

        definitionsLoaded = true;
        skillDefinitionsById.Clear();

        if (globalSkillAssets != null)
        {
            for (int i = 0; i < globalSkillAssets.Count; i++)
            {
                RegisterSkillAsset(globalSkillAssets[i]);
            }
        }

        if (!string.IsNullOrWhiteSpace(skillAssetResourcesPath))
        {
            SkillDataSO[] resourcesSkills = Resources.LoadAll<SkillDataSO>(skillAssetResourcesPath.Trim());
            for (int i = 0; i < resourcesSkills.Length; i++)
            {
                RegisterSkillAsset(resourcesSkills[i]);
            }
        }

        TextAsset csvAsset = skillTableCsv != null ? skillTableCsv : LoadSkillTableCsv();
        if (csvAsset != null)
        {
            RegisterSkillCsv(StageTableParser.ReadTextAsset(csvAsset));
        }
    }

    private TextAsset LoadSkillTableCsv()
    {
#if UNITY_EDITOR
        if (!string.IsNullOrWhiteSpace(skillTableCsvAssetPath))
        {
            TextAsset editorAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(skillTableCsvAssetPath.Trim().Replace('\\', '/'));
            if (editorAsset != null)
            {
                return editorAsset;
            }
        }
#endif

        if (!string.IsNullOrWhiteSpace(skillTableCsvResourcePath))
        {
            return Resources.Load<TextAsset>(skillTableCsvResourcePath.Trim());
        }

        return null;
    }

    private void RegisterSkillAsset(SkillDataSO skillAsset)
    {
        if (skillAsset == null || string.IsNullOrWhiteSpace(skillAsset.SkillID))
        {
            return;
        }

        RegisterDefinition(new SkillDefinition
        {
            SkillID = skillAsset.SkillID.Trim(),
            TargetType = skillAsset.TargetType,
            TriggerType = skillAsset.TriggerType,
            EffectType = skillAsset.EffectType,
            EffectParams = skillAsset.EffectParams
        });
    }

    private void RegisterSkillCsv(string csvText)
    {
        List<List<string>> rows = StageTableParser.ParseCsvRows(csvText);
        if (rows.Count == 0)
        {
            return;
        }

        int headerRowIndex = FindHeaderRow(rows, "SkillID");
        if (headerRowIndex < 0)
        {
            return;
        }

        Dictionary<string, int> columns = BuildSkillColumnIndex(rows[headerRowIndex]);
        for (int rowIndex = headerRowIndex + 1; rowIndex < rows.Count; rowIndex++)
        {
            List<string> row = rows[rowIndex];
            if (IsRowEmpty(row))
            {
                continue;
            }

            string skillId = GetCell(row, columns, "SkillID");
            if (string.IsNullOrWhiteSpace(skillId))
            {
                continue;
            }

            RegisterDefinition(new SkillDefinition
            {
                SkillID = skillId.Trim(),
                TargetType = ParseInt(GetCell(row, columns, "TargetType"), TargetSelf),
                TriggerType = GetCell(row, columns, "TriggerType"),
                EffectType = ParseInt(GetCell(row, columns, "EffectType"), EffectModifyAttribute),
                EffectParams = GetCell(row, columns, "EffectParams")
            });
        }
    }

    private void RegisterDefinition(SkillDefinition definition)
    {
        if (definition == null || string.IsNullOrWhiteSpace(definition.SkillID))
        {
            return;
        }

        if (definition.TargetType == TargetPlayerFunds
            && (!IsBattleEndGoldTrigger(definition) || !IsGrantFundsMechanism(definition)))
        {
            WarnInvalidPlayerFundsTargetOnce(definition, "TargetType 106 is reserved for battle-end {GrantFunds,Amount} skills.");
        }

        string skillId = definition.SkillID.Trim();
        if (!skillDefinitionsById.TryGetValue(skillId, out List<SkillDefinition> definitions))
        {
            definitions = new List<SkillDefinition>();
            skillDefinitionsById[skillId] = definitions;
        }

        if (string.IsNullOrWhiteSpace(definition.EffectId))
        {
            definition.EffectId = skillId + "#" + definitions.Count.ToString(CultureInfo.InvariantCulture);
        }

        definitions.Add(definition);
    }

    private UnitSkillRuntime EnsureRuntimeBook(UnitLogic unit)
    {
        if (unit == null)
        {
            return null;
        }

        if (runtimeByUnit.TryGetValue(unit, out UnitSkillRuntime runtime))
        {
            return runtime;
        }

        runtime = new UnitSkillRuntime(unit, GetSkillDefinitionsForUnit(unit));
        runtimeByUnit[unit] = runtime;
        return runtime;
    }

    private List<SkillDefinition> GetSkillDefinitionsForUnit(UnitLogic unit)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        if (unit == null || unit.unitDataConfig == null)
        {
            return result;
        }

        UnitLogicDataSO unitData = unit.unitDataConfig;
        List<string> ids = SplitTopLevel(unitData.skillIds);
        List<string> bayonetSkillIds = SplitTopLevel(unitData.bayonetId);
        for (int i = 0; i < bayonetSkillIds.Count; i++)
        {
            ids.Add(bayonetSkillIds[i]);
        }

        HashSet<string> seenSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < ids.Count; i++)
        {
            string skillId = ids[i].Trim();
            if (string.IsNullOrWhiteSpace(skillId) || !seenSkillIds.Add(skillId))
            {
                continue;
            }

            if (skillDefinitionsById.TryGetValue(skillId, out List<SkillDefinition> definitions))
            {
                for (int definitionIndex = 0; definitionIndex < definitions.Count; definitionIndex++)
                {
                    AddUniqueDefinition(result, definitions[definitionIndex]);
                }
            }
            else
            {
                WarnMissingSkillIdOnce(skillId, unit);
            }
        }

        return result;
    }

    private List<SkillDefinition> GetSkillDefinitionsForIds(IReadOnlyList<string> skillIds, string warningContext)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        if (skillIds == null)
        {
            return result;
        }

        HashSet<string> seenSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < skillIds.Count; i++)
        {
            string skillId = skillIds[i];
            if (string.IsNullOrWhiteSpace(skillId))
            {
                continue;
            }

            skillId = skillId.Trim();
            if (!seenSkillIds.Add(skillId))
            {
                WarnDuplicateTraitSkillIdOnce(skillId, warningContext);
                continue;
            }

            if (skillDefinitionsById.TryGetValue(skillId, out List<SkillDefinition> definitions))
            {
                for (int definitionIndex = 0; definitionIndex < definitions.Count; definitionIndex++)
                {
                    AddUniqueDefinition(result, definitions[definitionIndex]);
                }
            }
            else
            {
                WarnMissingSkillIdOnce(skillId, warningContext);
            }
        }

        return result;
    }

    private void AddUniqueDefinition(List<SkillDefinition> definitions, SkillDefinition definition)
    {
        if (definitions == null || definition == null)
        {
            return;
        }

        if (!definitions.Contains(definition))
        {
            definitions.Add(definition);
        }
    }

    private void InvokeUnitTrigger(UnitLogic source, int triggerType, UnitLogic eventTarget, float firepowerAtCriticalHit = -1f, int resolutionPhase = -1)
    {
        if (resolutionPhase < 0)
        {
            InvokeUnitTrigger(source, triggerType, eventTarget, firepowerAtCriticalHit, 0);
            InvokeUnitTrigger(source, triggerType, eventTarget, firepowerAtCriticalHit, 1);
            return;
        }

        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null || runtime.SkillDefinitions.Count == 0)
        {
            return;
        }

        for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
        {
            SkillDefinition skill = runtime.SkillDefinitions[i];
            if (ReadTriggerKind(skill) == triggerType
                && MatchesResolutionPhase(skill, resolutionPhase))
            {
                InvokeSkill(skill, source, eventTarget, firepowerAtCriticalHit);
            }
        }
    }

    private bool MatchesResolutionPhase(SkillDefinition skill, int resolutionPhase)
    {
        if (resolutionPhase < 0)
        {
            return true;
        }

        bool isMaximumHealthModifier = IsMaximumHealthModifier(skill);
        return resolutionPhase == 0 ? isMaximumHealthModifier : !isMaximumHealthModifier;
    }

    private bool IsMaximumHealthModifier(SkillDefinition skill)
    {
        if (skill == null || skill.EffectType != EffectModifyAttribute)
        {
            return false;
        }

        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count == 0)
        {
            return false;
        }

        string statName = NormalizeKey(parts[0]);
        return statName == "basehp" || statName == "maxhp" || statName == "hp";
    }

    private void InvokeCountedTrigger(UnitLogic source, int triggerType, UnitLogic eventTarget)
    {
        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null || runtime.SkillDefinitions.Count == 0)
        {
            return;
        }

        for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
        {
            SkillDefinition skill = runtime.SkillDefinitions[i];
            if (ReadTriggerKind(skill) != triggerType)
            {
                continue;
            }

            int interval = Mathf.Max(1, Mathf.RoundToInt(ReadTriggerNumber(skill, 1f)));
            string key = skill.SkillID + "_" + triggerType;
            int count = runtime.GetAndIncrementCount(key);
            if (count % interval == 0)
            {
                InvokeSkill(skill, source, eventTarget);
            }
        }
    }

    private void TickPeriodicSkills(float deltaTime)
    {
        CleanupNullRuntimeBooks();

        scratchRuntimeBooks.Clear();
        foreach (KeyValuePair<UnitLogic, UnitSkillRuntime> pair in runtimeByUnit)
        {
            scratchRuntimeBooks.Add(pair.Value);
        }

        for (int runtimeIndex = 0; runtimeIndex < scratchRuntimeBooks.Count; runtimeIndex++)
        {
            UnitSkillRuntime runtime = scratchRuntimeBooks[runtimeIndex];
            UnitLogic source = runtime != null ? runtime.Owner : null;
            if (!IsUsableSkillSource(source) || runtime == null || runtime.SkillDefinitions.Count == 0)
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) != TriggerPeriodic)
                {
                    continue;
                }

                float interval = Mathf.Max(0.1f, ReadTriggerNumber(skill, 1f));
                string key = skill.SkillID + "_" + TriggerPeriodic;
                float elapsed = runtime.AddPeriodicTime(key, deltaTime);
                if (elapsed < interval)
                {
                    continue;
                }

                runtime.SetPeriodicTime(key, elapsed - interval);
                InvokeSkill(skill, source, null);
            }
        }

        TickPeriodicTraitSkills(deltaTime);
    }

    private void BuildTraitSkillRuntimes()
    {
        traitSkillRuntimes.Clear();
        if (SynergyManager.HasInstance)
        {
            IReadOnlyList<ActiveTraitTierModel> activeTiers = SynergyManager.Instance.ActiveTraitTiers;
            for (int i = 0; i < activeTiers.Count; i++)
            {
                ActiveTraitTierModel activeTier = activeTiers[i];
                if (activeTier == null || activeTier.SkillIds == null || activeTier.SkillIds.Count == 0)
                {
                    WarnTraitTierWithoutSkillOnce(activeTier);
                    continue;
                }

                List<SkillDefinition> definitions = GetSkillDefinitionsForIds(activeTier.SkillIds, GetTraitTierWarningContext(activeTier));
                if (definitions.Count > 0)
                {
                    traitSkillRuntimes.Add(new TraitSkillRuntime(activeTier, definitions));
                }
            }
        }

        BuildEnemyTraitSkillRuntimes();
    }

    private void BuildEnemyTraitSkillRuntimes()
    {
        Dictionary<TraitSO, List<UnitLogic>> unitsByTrait = new Dictionary<TraitSO, List<UnitLogic>>();
        HashSet<string> countedUnitKeys = new HashSet<string>();
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit == null || unit.faction != UnitFaction.Enemy || !IsUsableTraitQualifier(unit))
            {
                continue;
            }

            string unitKey = unit.GetSynergyIdentityKey();
            if (!countedUnitKeys.Add(unitKey))
            {
                continue;
            }

            IReadOnlyList<TraitSO> traits = unit.RuntimeTraits;
            for (int traitIndex = 0; traitIndex < traits.Count; traitIndex++)
            {
                TraitSO trait = traits[traitIndex];
                if (trait == null)
                {
                    continue;
                }

                if (!unitsByTrait.TryGetValue(trait, out List<UnitLogic> units))
                {
                    units = new List<UnitLogic>();
                    unitsByTrait[trait] = units;
                }

                units.Add(unit);
            }
        }

        foreach (KeyValuePair<TraitSO, List<UnitLogic>> entry in unitsByTrait)
        {
            TraitSynergyDisplayModel displayModel = new TraitSynergyDisplayModel(entry.Key, entry.Value.Count);
            ActiveTraitTierModel activeTier = new ActiveTraitTierModel(displayModel, entry.Value);
            if (activeTier.SkillIds == null || activeTier.SkillIds.Count == 0)
            {
                continue;
            }

            List<SkillDefinition> definitions = GetSkillDefinitionsForIds(activeTier.SkillIds, GetTraitTierWarningContext(activeTier));
            if (definitions.Count > 0)
            {
                traitSkillRuntimes.Add(new TraitSkillRuntime(activeTier, definitions));
            }
        }
    }

    private void InvokeTraitTrigger(int triggerType, UnitLogic eventTarget, int resolutionPhase = -1)
    {
        if (resolutionPhase < 0)
        {
            InvokeTraitTrigger(triggerType, eventTarget, 0);
            InvokeTraitTrigger(triggerType, eventTarget, 1);
            return;
        }

        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || runtime.SkillDefinitions.Count == 0)
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) == triggerType && MatchesResolutionPhase(skill, resolutionPhase))
                {
                    InvokeTraitSkill(runtime, skill, eventTarget);
                }
            }
        }
    }

    private void TickPeriodicTraitSkills(float deltaTime)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || runtime.SkillDefinitions.Count == 0)
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) != TriggerPeriodic)
                {
                    continue;
                }

                float interval = Mathf.Max(0.1f, ReadTriggerNumber(skill, 1f));
                string key = skill.SkillID + "_" + TriggerPeriodic;
                float elapsed = runtime.AddPeriodicTime(key, deltaTime);
                if (elapsed < interval)
                {
                    continue;
                }

                runtime.SetPeriodicTime(key, elapsed - interval);
                InvokeTraitSkill(runtime, skill, null);
            }
        }
    }

    // Event-triggered trait skills must be started by the unit which actually fired,
    // used a bayonet attack, or died. The qualifying-unit snapshot is fixed at battle
    // start, so summons can never become an event source during this battle.
    private void InvokeTraitEventTrigger(int triggerType, UnitLogic eventSource, UnitLogic eventTarget)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(eventSource))
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) != triggerType)
                {
                    continue;
                }

                if (IsSummonSkill(skill))
                {
                    ApplyTraitSummon(runtime, skill, eventSource, eventTarget);
                }
                else
                {
                    InvokeSkill(skill, eventSource, eventTarget);
                }
            }
        }
    }

    private void InvokeTraitRepeatableEventTrigger(int triggerType, UnitLogic eventSource, UnitLogic eventTarget, float firepowerAtCriticalHit = -1f)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(eventSource))
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) == triggerType)
                {
                    if (IsSummonSkill(skill))
                    {
                        ApplyTraitSummon(runtime, skill, eventSource, eventTarget);
                    }
                    else
                    {
                        InvokeSkill(skill, eventSource, eventTarget, firepowerAtCriticalHit);
                    }
                }
            }
        }
    }

    private void InvokeTraitKillTrigger(UnitLogic killer, UnitLogic killedUnit)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(killer))
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) != TriggerKill || skill == null)
                {
                    continue;
                }

                if (IsSummonSkill(skill))
                {
                    ApplyTraitSummon(runtime, skill, killer, killedUnit);
                    continue;
                }

                InvokeSkill(skill, killer, killedUnit);
            }
        }
    }

    private void InvokeTraitCountedTrigger(UnitLogic eventSource, int triggerType, UnitLogic eventTarget)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(eventSource))
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                SkillDefinition skill = runtime.SkillDefinitions[i];
                if (ReadTriggerKind(skill) != triggerType)
                {
                    continue;
                }

                int interval = Mathf.Max(1, Mathf.RoundToInt(ReadTriggerNumber(skill, 1f)));
                if (runtime.IncrementEventCount(skill, triggerType, eventSource) % interval == 0)
                {
                    if (IsSummonSkill(skill))
                    {
                        ApplyTraitSummon(runtime, skill, eventSource, eventTarget);
                    }
                    else
                    {
                        InvokeSkill(skill, eventSource, eventTarget);
                    }
                }
            }
        }
    }

    private bool IsActiveTraitSkillForSource(UnitLogic source, SkillDefinition skill, int triggerType)
    {
        if (source == null || skill == null)
        {
            return false;
        }

        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(source))
            {
                continue;
            }

            for (int i = 0; i < runtime.SkillDefinitions.Count; i++)
            {
                if (ReadTriggerKind(runtime.SkillDefinitions[i]) == triggerType
                    && string.Equals(runtime.SkillDefinitions[i].SkillID, skill.SkillID, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void InvokeTraitSkill(TraitSkillRuntime runtime, SkillDefinition skill, UnitLogic eventTarget)
    {
        if (runtime == null || skill == null || resolvingDepth >= MaxSkillChainDepth)
        {
            return;
        }

        if (IsSummonSkill(skill))
        {
            UnitLogic summonSource = FindTraitContextSource(runtime);
            if (summonSource != null)
            {
                ApplyTraitSummon(runtime, skill, summonSource, eventTarget);
            }

            return;
        }

        if (ShouldInvokeTraitSkillPerQualifyingUnit(skill.TargetType))
        {
            for (int i = 0; i < runtime.QualifyingUnits.Count; i++)
            {
                UnitLogic source = runtime.QualifyingUnits[i];
                if (IsUsableTraitQualifier(source))
                {
                    InvokeSkill(skill, source, eventTarget);
                }
            }

            return;
        }

        UnitLogic contextSource = FindTraitContextSource(runtime);
        if (contextSource == null)
        {
            return;
        }

        resolvingDepth++;
        try
        {
            ResolveTraitTargets(skill.TargetType, runtime, contextSource, eventTarget, scratchTargets);
            if (scratchTargets.Count == 0 && ShouldFallbackToSourceForCustomMechanism(skill))
            {
                scratchTargets.Add(contextSource);
            }

            List<UnitLogic> targets = new List<UnitLogic>(scratchTargets);
            ApplyEffect(skill, contextSource, targets, eventTarget, FormulaContextMode.Target);
        }
        finally
        {
            resolvingDepth--;
        }
    }

    private bool ShouldInvokeTraitSkillPerQualifyingUnit(int targetType)
    {
        switch (targetType)
        {
            case TargetSelf:
            case TargetNearbyAllies:
            case TargetNearestAlly:
            case TargetRandomAlly:
            case TargetCurrentAttackTarget:
                return true;
            default:
                return false;
        }
    }

    private void ResolveTraitTargets(int targetType, TraitSkillRuntime runtime, UnitLogic contextSource, UnitLogic eventTarget, List<UnitLogic> result)
    {
        result.Clear();
        if (runtime == null || contextSource == null)
        {
            return;
        }

        switch (targetType)
        {
            case TargetAllDeployed:
                CollectFriendlyUnits(contextSource, false, result);
                break;
            case TargetSameTraitAllies:
                AddQualifyingTraitUnits(runtime, result);
                break;
            case TargetAllSummons:
                CollectSummonedUnits(contextSource.faction, result);
                break;
            case TargetAllOwned:
                CollectFriendlyUnits(contextSource, true, result);
                break;
            case TargetAllEnemies:
                CollectEnemyUnits(contextSource, result);
                break;
            case TargetAllUnits:
                CollectAllUnits(result);
                break;
            default:
                ResolveTargets(targetType, contextSource, eventTarget, result);
                break;
        }
    }

    private void AddQualifyingTraitUnits(TraitSkillRuntime runtime, List<UnitLogic> result)
    {
        if (runtime == null || result == null)
        {
            return;
        }

        for (int i = 0; i < runtime.QualifyingUnits.Count; i++)
        {
            UnitLogic unit = runtime.QualifyingUnits[i];
            if (IsUsableTraitQualifier(unit))
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private UnitLogic FindTraitContextSource(TraitSkillRuntime runtime)
    {
        if (runtime == null)
        {
            return null;
        }

        for (int i = 0; i < runtime.QualifyingUnits.Count; i++)
        {
            UnitLogic unit = runtime.QualifyingUnits[i];
            if (IsUsableTraitQualifier(unit))
            {
                return unit;
            }
        }

        return null;
    }

    private bool IsUsableTraitQualifier(UnitLogic unit)
    {
        return IsUsableSkillSource(unit) && IsBattlefieldUnit(unit) && !unit.IsSummoned;
    }

    private string GetTraitTierWarningContext(ActiveTraitTierModel activeTier)
    {
        if (activeTier == null || activeTier.Trait == null)
        {
            return "trait tier";
        }

        string traitName = !string.IsNullOrWhiteSpace(activeTier.Trait.traitName)
            ? activeTier.Trait.traitName
            : activeTier.Trait.name;
        return traitName + " tier " + activeTier.UnitCount;
    }

    private void WarnTraitTierWithoutSkillOnce(ActiveTraitTierModel activeTier)
    {
        string context = GetTraitTierWarningContext(activeTier);
        if (!warnedTraitTiersWithoutSkill.Add(context))
        {
            return;
        }

        Debug.LogWarning("[SkillRuntime] Active " + context + " has no SkillID and will not produce a battle effect.");
    }

    private void InvokeSkill(SkillDefinition skill, UnitLogic source, UnitLogic eventTarget, float firepowerAtCriticalHit = -1f)
    {
        if (skill == null || source == null || resolvingDepth >= MaxSkillChainDepth)
        {
            return;
        }

        resolvingDepth++;
        try
        {
            ResolveTargets(skill.TargetType, source, eventTarget, scratchTargets);
            if (scratchTargets.Count == 0 && ShouldFallbackToSourceForCustomMechanism(skill))
            {
                scratchTargets.Add(source);
            }

            List<UnitLogic> targets = new List<UnitLogic>(scratchTargets);
            ApplyEffect(skill, source, targets, eventTarget, FormulaContextMode.Source, firepowerAtCriticalHit);
        }
        finally
        {
            resolvingDepth--;
        }
    }

    private void ApplyEffect(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, UnitLogic eventTarget, FormulaContextMode formulaContextMode, float firepowerAtCriticalHit = -1f)
    {
        if (skill != null && skill.TargetType == TargetPlayerFunds)
        {
            if (!IsBattleEndGoldTrigger(skill) || !IsGrantFundsMechanism(skill))
            {
                WarnInvalidPlayerFundsTargetOnce(skill, "TargetType 106 is reserved for battle-end {GrantFunds,Amount} skills.");
            }

            return;
        }

        switch (skill.EffectType)
        {
            case EffectModifyAttribute:
                ApplyAttributeModifier(skill, source, targets, formulaContextMode);
                break;
            case EffectRecoverResource:
                ApplyResourceRecovery(skill, source, targets, formulaContextMode);
                break;
            case EffectFireDamage:
                ApplyDamageEffect(skill, source, targets, AttackDamageTrack.Fire, formulaContextMode);
                break;
            case EffectBayonetDamage:
                ApplyDamageEffect(skill, source, targets, AttackDamageTrack.Bayonet, formulaContextMode);
                break;
            case EffectCustomMechanism:
                ApplyCustomMechanismEffect(skill, source, targets, eventTarget, formulaContextMode);
                break;
            case EffectFollowupProjectile:
                ApplyFollowupProjectile(skill, source, eventTarget, firepowerAtCriticalHit);
                break;
            default:
                WarnUnsupportedEffectOnce(skill, "unsupported EffectType=" + skill.EffectType + ".");
                break;
        }
    }

    private bool ShouldFallbackToSourceForCustomMechanism(SkillDefinition skill)
    {
        if (skill == null || skill.EffectType != EffectCustomMechanism)
        {
            return false;
        }

        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count == 0)
        {
            return false;
        }

        switch (NormalizeKey(parts[0]))
        {
            case "shield":
            case "temporaryshield":
            case "301":
            case "summon":
            case "summonunit":
            case "302":
            case "revive":
            case "reviveunit":
            case "303":
            case "killstack":
            case "killstacking":
            case "305":
            case "distanceattackamp":
            case "distanceattackamplifier":
            case "armorbreak":
                return true;
            default:
                return false;
        }
    }

    private void ApplyCustomMechanismEffect(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, UnitLogic eventTarget, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count == 0)
        {
            Debug.LogWarning("[SkillRuntime] EffectType 300 needs {MechanismName,...params}: " + skill.SkillID);
            return;
        }

        SkillDefinition parameterView = new SkillDefinition
        {
            SkillID = skill.SkillID,
            EffectId = skill.EffectId,
            TargetType = skill.TargetType,
            TriggerType = skill.TriggerType,
            EffectType = skill.EffectType,
            EffectParams = JoinParams(parts, 1)
        };

        switch (NormalizeKey(parts[0]))
        {
            case "shield":
            case "temporaryshield":
            case "301":
                ApplyTemporaryShield(parameterView, source, targets, formulaContextMode);
                break;
            case "damage":
            case "firedamage":
            case "fire":
            case "201":
                ApplyDamageEffect(parameterView, source, targets, AttackDamageTrack.Fire, formulaContextMode);
                break;
            case "bayonetdamage":
            case "bayonet":
            case "melee":
            case "202":
                ApplyDamageEffect(parameterView, source, targets, AttackDamageTrack.Bayonet, formulaContextMode);
                break;
            case "summon":
            case "summonunit":
            case "302":
                ApplySummon(
                    parameterView,
                    source,
                    eventTarget,
                    BuildUnitSummonPoolKey(source, parameterView),
                    source.GetDisplayName());
                break;
            case "revive":
            case "reviveunit":
            case "303":
                ApplyRevive(parameterView, source, targets, formulaContextMode);
                break;
            case "killstack":
            case "killstacking":
            case "305":
                ApplyKillStack(parameterView, source, eventTarget);
                break;
            case "distanceattackamp":
            case "distanceattackamplifier":
                ApplyDistanceAttackAmplifier(parameterView, targets);
                break;
            case "armorbreak":
                ApplyArmorBreak(parameterView, source, targets, formulaContextMode);
                break;
            case "selfdestruct":
            case "selfdestruction":
                ApplySelfDestruct(parameterView, source);
                break;
            default:
                WarnUnsupportedEffectOnce(skill, "unknown EffectType=300 mechanism '" + parts[0] + "'.");
                break;
        }
    }

    private void ApplySelfDestruct(SkillDefinition skill, UnitLogic source)
    {
        if (skill == null || source == null || !source.IsAlive || selfDestructTriggeredUnits.Contains(source))
        {
            return;
        }

        string damageFormula = SingleFormulaParam(skill.EffectParams);
        if (!TryEvaluateFormulaStrict(damageFormula, source, out float explosionDamage) || explosionDamage <= 0f)
        {
            WarnInvalidSelfDestructConfigOnce(skill, "requires a valid positive damage formula.");
            return;
        }

        if (!source.HasGridPosition)
        {
            WarnInvalidSelfDestructConfigOnce(skill, "requires the source to have a battlefield grid position.");
            return;
        }

        List<UnitLogic> targets = new List<UnitLogic>();
        CollectSelfDestructTargets(source, targets);
        selfDestructTriggeredUnits.Add(source);

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target != null && target.IsAlive)
            {
                target.ReceiveDamage(
                    explosionDamage,
                    source.firePenPct,
                    source.firePenFlat,
                    AttackDamageTrack.Fire,
                    source);
            }
        }

        source.ForceDie();
    }

    private void CollectSelfDestructTargets(UnitLogic source, List<UnitLogic> result)
    {
        result.Clear();
        if (source == null || !source.HasGridPosition)
        {
            return;
        }

        Vector2Int sourceCell = source.GridPosition;
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic candidate = activeUnits[i];
            if (candidate == null
                || !candidate.IsAlive
                || !candidate.HasGridPosition
                || !IsHostile(source, candidate)
                || (!IsBattlefieldUnit(candidate) && !candidate.IsSummoned))
            {
                continue;
            }

            Vector2Int offset = candidate.GridPosition - sourceCell;
            if (Mathf.Abs(offset.x) <= 1 && Mathf.Abs(offset.y) <= 1)
            {
                AddUniqueUnit(result, candidate);
            }
        }
    }

    private bool TryEvaluateFormulaStrict(string formula, UnitLogic source, out float result)
    {
        result = 0f;
        string cleaned = StripOuterBraces(formula);
        if (string.IsNullOrWhiteSpace(cleaned) || source == null)
        {
            return false;
        }

        bool hasUnknownIdentifier = false;
        FormulaParser parser = new FormulaParser(cleaned, name =>
        {
            if (TryGetStat(source, name, out float value))
            {
                return value;
            }

            hasUnknownIdentifier = true;
            return 0f;
        });

        return !hasUnknownIdentifier
            && parser.TryEvaluate(out result)
            && !float.IsNaN(result)
            && !float.IsInfinity(result);
    }

    private void WarnInvalidSelfDestructConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed SelfDestruct>";
        if (warnedInvalidSelfDestructConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] SelfDestruct skill " + skillId + " " + message);
        }
    }

    private void ApplyDistanceAttackAmplifier(SkillDefinition skill, List<UnitLogic> targets)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count < 2)
        {
            WarnInvalidDistanceAttackConfigOnce(skill, "needs {DistanceAttackAmp,BonusPerGridPercent,MaxBonusPercent}.");
            return;
        }

        float bonusPerGridPercent = ParseFloat(parts[0], -1f);
        float maxBonusPercent = ParseFloat(parts[1], -1f);
        if (bonusPerGridPercent <= 0f || maxBonusPercent <= 0f)
        {
            WarnInvalidDistanceAttackConfigOnce(skill, "requires positive BonusPerGridPercent and MaxBonusPercent values.");
            return;
        }

        string skillId = string.IsNullOrWhiteSpace(skill.SkillID) ? "DistanceAttackAmp" : skill.SkillID.Trim();
        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target != null)
            {
                target.AddOrUpdateDistanceAttackAmplifier(skillId, bonusPerGridPercent, maxBonusPercent);
            }
        }
    }

    private void ApplyKillStack(SkillDefinition skill, UnitLogic source, UnitLogic killedUnit)
    {
        if (source == null
            || killedUnit == null
            || !IsHostile(source, killedUnit))
        {
            return;
        }

        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count < 3)
        {
            WarnInvalidKillStackConfigOnce(skill, "needs {KillStack,FireBonusPerStack,BayonetBonusPerStack,MaxStacks,CalculationMode}.");
            return;
        }

        float fireBonusPerStack = ParseFloat(parts[0], -1f);
        float bayonetBonusPerStack = ParseFloat(parts[1], -1f);
        int maxStacks = ParseInt(parts[2], 0);
        if (fireBonusPerStack < 0f || bayonetBonusPerStack < 0f || maxStacks <= 0)
        {
            WarnInvalidKillStackConfigOnce(skill, "requires non-negative percentages and a positive MaxStacks value.");
            return;
        }

        if (!TryParseCalculationMode(parts.Count >= 4 ? parts[3] : "BasePercent", out AttributeCalculationMode calculationMode)
            || calculationMode == AttributeCalculationMode.Flat)
        {
            WarnInvalidKillStackConfigOnce(skill, "requires CalculationMode BasePercent or MultiplierPercent.");
            return;
        }

        if (!killStackRuntimesByUnit.TryGetValue(source, out Dictionary<string, KillStackRuntime> runtimes))
        {
            runtimes = new Dictionary<string, KillStackRuntime>(StringComparer.OrdinalIgnoreCase);
            killStackRuntimesByUnit[source] = runtimes;
        }

        string skillId = string.IsNullOrWhiteSpace(skill.SkillID) ? "KillStack" : skill.SkillID.Trim();
        if (!runtimes.TryGetValue(skillId, out KillStackRuntime runtime))
        {
            runtime = new KillStackRuntime(
                source,
                skillId,
                fireBonusPerStack,
                bayonetBonusPerStack,
                maxStacks,
                calculationMode);
            runtimes.Add(skillId, runtime);
        }

        if (runtime.StackCount >= runtime.MaxStacks)
        {
            return;
        }

        runtime.StackCount++;
        UpsertKillStackModifier(runtime, "firedamage", runtime.FireBonusPerStack, runtime.FireModifierIdentity);
        UpsertKillStackModifier(runtime, "bayonetdamage", runtime.BayonetBonusPerStack, runtime.BayonetModifierIdentity);
        UnitDetailPanelUI.ResolveInstance()?.RefreshIfShowing(source);
    }

    private void UpsertKillStackModifier(KillStackRuntime runtime, string statName, float ratePerStack, string identityKey)
    {
        if (runtime == null || runtime.Source == null)
        {
            return;
        }

        ActiveStatModifier modifier = FindActiveStatModifier(runtime.Source, identityKey);
        float contribution;
        int contributionStacks;
        if (runtime.CalculationMode == AttributeCalculationMode.MultiplierPercent)
        {
            contribution = Mathf.Pow(1f + ratePerStack, runtime.StackCount) - 1f;
            contributionStacks = 1;
        }
        else
        {
            contribution = ratePerStack;
            contributionStacks = runtime.StackCount;
        }

        if (modifier == null)
        {
            modifier = new ActiveStatModifier(
                runtime.Source,
                statName,
                runtime.SourceKey,
                identityKey,
                runtime.CalculationMode,
                contribution,
                -1f,
                runtime.MaxStacks,
                GetOrCreateStatSkillOrder(runtime.SourceKey));
            activeStatModifiers.Add(modifier);
        }

        modifier.CalculationMode = runtime.CalculationMode;
        modifier.SnapshotAmount = contribution;
        modifier.StackCount = contributionStacks;
        modifier.MaxStacks = runtime.MaxStacks;
        modifier.RemainingSeconds = -1f;
        RebuildStat(runtime.Source, statName);
    }

    private bool IsSummonSkill(SkillDefinition skill)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count == 0)
        {
            return false;
        }

        string mechanism = NormalizeKey(parts[0]);
        return mechanism == "summon" || mechanism == "summonunit" || mechanism == "302";
    }

    private void ApplyTraitSummon(TraitSkillRuntime runtime, SkillDefinition traitSkill, UnitLogic eventSource, UnitLogic eventTarget)
    {
        if (runtime == null || traitSkill == null || eventSource == null)
        {
            return;
        }

        List<string> parts = SplitTopLevel(traitSkill.EffectParams);
        if (parts.Count == 0)
        {
            return;
        }

        SkillDefinition parameterView = new SkillDefinition
        {
            SkillID = traitSkill.SkillID,
            EffectId = traitSkill.EffectId,
            TargetType = traitSkill.TargetType,
            TriggerType = traitSkill.TriggerType,
            EffectType = traitSkill.EffectType,
            EffectParams = JoinParams(parts, 1)
        };

        ApplySummon(
            parameterView,
            eventSource,
            eventTarget,
            BuildTraitSummonPoolKey(runtime, eventSource, parameterView),
            GetTraitSummonSourceLabel(runtime));
    }

    private void ApplySummon(
        SkillDefinition skill,
        UnitLogic source,
        UnitLogic eventTarget,
        string poolKey,
        string sourceLabel)
    {
        if (source == null)
        {
            return;
        }

        int triggerType = ReadTriggerKind(skill);
        if (triggerType == TriggerKill
            && (eventTarget == null || source.IsSummoned || !IsHostile(source, eventTarget)))
        {
            return;
        }

        if (triggerType == TriggerDeath && (!source.HasGridPosition || !IsBattlefieldUnit(source)))
        {
            LogSummon(source.faction, sourceLabel, "死亡时不在战场格内，本次丢弃。");
            return;
        }

        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count != 4)
        {
            WarnInvalidSummonConfigOnce(skill, "needs {Summon,ChessId,Y,X,Z}.");
            return;
        }

        string chessId = parts[0].Trim();
        if (!TryParsePositiveInt(parts[1], out int spawnCount)
            || !TryParsePositiveInt(parts[2], out int triggersRequired)
            || !TryParsePositiveInt(parts[3], out int maxActiveCount))
        {
            WarnInvalidSummonConfigOnce(skill, "requires a ChessId and positive integer Y, X, Z values.");
            return;
        }

        UnitDataManager dataManager = UnitDataManager.Instance;
        if (dataManager == null || !dataManager.TryGetUnitData(chessId, out UnitLogicDataSO summonedData) || summonedData == null)
        {
            WarnInvalidSummonConfigOnce(skill, "references missing summon ChessId '" + chessId + "'.");
            return;
        }

        SummonRecipe recipe = new SummonRecipe(skill.SkillID, chessId, triggersRequired, spawnCount, maxActiveCount);
        string capKey = BuildSummonCapKey(source.faction, chessId);
        if (!summonTriggerLedger.TryRegisterRecipe(capKey, recipe, out string registrationError))
        {
            WarnInvalidSummonConfigOnce(skill, registrationError);
            return;
        }

        int activeCount = CountActiveSummons(source.faction, chessId);
        SummonTriggerAttempt attempt = summonTriggerLedger.RecordEffectiveTrigger(poolKey, capKey, recipe, activeCount);
        switch (attempt.Kind)
        {
            case SummonTriggerAttemptKind.Progress:
                LogSummon(source.faction, sourceLabel, "触发池 " + attempt.TriggerProgress + "/" + attempt.TriggersRequired + "。");
                return;
            case SummonTriggerAttemptKind.CapReached:
                LogSummon(source.faction, sourceLabel, "触发池达到 " + attempt.TriggersRequired + "/" + attempt.TriggersRequired + "，但 " + chessId + " 已达在场上限 " + maxActiveCount + "，本次丢弃。");
                return;
            case SummonTriggerAttemptKind.Invalid:
                WarnInvalidSummonConfigOnce(skill, "could not record an effective trigger.");
                return;
        }

        int spawnedCount = 0;
        for (int i = 0; i < attempt.RequestedSpawnCount; i++)
        {
            if (SpawnSummonedUnit(source, source, chessId, false))
            {
                spawnedCount++;
            }
            else
            {
                break;
            }
        }

        if (spawnedCount <= 0)
        {
            LogSummon(source.faction, sourceLabel, "触发池达到 " + triggersRequired + "/" + triggersRequired + "，但没有可用召唤格，本次丢弃。");
            return;
        }

        int activeAfterSpawn = CountActiveSummons(source.faction, chessId);
        string partialSuffix = spawnedCount < spawnCount ? "，其余名额已丢弃" : string.Empty;
        LogSummon(source.faction, sourceLabel, "生成 " + spawnedCount + " 个 " + chessId + "（在场 " + activeAfterSpawn + "/" + maxActiveCount + "）" + partialSuffix + "。");
    }

    private string BuildUnitSummonPoolKey(UnitLogic source, SkillDefinition skill)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "Summon";
        return "Unit:" + (source != null ? source.GetInstanceID().ToString() : "0") + ":" + skillId;
    }

    private string BuildTraitSummonPoolKey(TraitSkillRuntime runtime, UnitLogic source, SkillDefinition skill)
    {
        ActiveTraitTierModel activeTier = runtime != null ? runtime.ActiveTier : null;
        TraitSO trait = activeTier != null ? activeTier.Trait : null;
        string traitId = trait != null && !string.IsNullOrWhiteSpace(trait.unionId)
            ? trait.unionId.Trim()
            : trait != null ? trait.name : "Trait";
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "Summon";
        int tierIndex = activeTier != null ? activeTier.ActiveTierIndex : -1;
        return "Trait:" + (source != null ? source.faction.ToString() : "Unknown") + ":" + traitId + ":" + tierIndex + ":" + skillId;
    }

    private string GetTraitSummonSourceLabel(TraitSkillRuntime runtime)
    {
        ActiveTraitTierModel activeTier = runtime != null ? runtime.ActiveTier : null;
        TraitSO trait = activeTier != null ? activeTier.Trait : null;
        string traitName = trait != null && !string.IsNullOrWhiteSpace(trait.traitName)
            ? trait.traitName
            : trait != null ? trait.name : "羁绊";
        return traitName + " 羁绊";
    }

    private string BuildSummonCapKey(UnitFaction faction, string chessId)
    {
        return faction + ":" + (chessId ?? string.Empty).Trim();
    }

    private int CountActiveSummons(UnitFaction faction, string chessId)
    {
        int count = 0;
        for (int i = summonedUnits.Count - 1; i >= 0; i--)
        {
            UnitLogic unit = summonedUnits[i];
            if (unit == null)
            {
                summonedUnits.RemoveAt(i);
                continue;
            }

            if (unit.IsAlive
                && unit.faction == faction
                && unit.unitDataConfig != null
                && string.Equals(unit.unitDataConfig.chessId, chessId, StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }

        return count;
    }

    private bool TryParsePositiveInt(string value, out int result)
    {
        return int.TryParse(value != null ? value.Trim() : string.Empty, NumberStyles.Integer, CultureInfo.InvariantCulture, out result)
            && result > 0;
    }

    private void WarnInvalidSummonConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID : "<unnamed Summon>";
        string warningKey = skillId + ":" + message;
        if (warnedInvalidSummonConfigs.Add(warningKey))
        {
            Debug.LogWarning("[SkillRuntime] Summon " + skillId + " " + message);
        }
    }

    private void LogSummon(UnitFaction faction, string sourceLabel, string message)
    {
        string factionLabel = faction == UnitFaction.Player ? "玩家" : faction == UnitFaction.Enemy ? "敌方" : "中立";
        CombatLogManager.LogRaw("<color=#FFB300>【召唤】</color>" + factionLabel + " " + sourceLabel + "：" + message);
    }

    private void CleanupKillStackEffects()
    {
        List<UnitLogic> affectedUnits = new List<UnitLogic>();
        foreach (KeyValuePair<UnitLogic, Dictionary<string, KillStackRuntime>> unitEntry in killStackRuntimesByUnit)
        {
            UnitLogic unit = unitEntry.Key;
            if (unit == null || unitEntry.Value == null)
            {
                continue;
            }

            foreach (KillStackRuntime runtime in unitEntry.Value.Values)
            {
                if (runtime == null)
                {
                    continue;
                }

                RemoveActiveStatModifierByIdentity(unit, runtime.FireModifierIdentity);
                RemoveActiveStatModifierByIdentity(unit, runtime.BayonetModifierIdentity);
            }

            affectedUnits.Add(unit);
        }

        killStackRuntimesByUnit.Clear();
        for (int i = 0; i < affectedUnits.Count; i++)
        {
            UnitLogic unit = affectedUnits[i];
            RebuildStat(unit, "firedamage");
            RebuildStat(unit, "bayonetdamage");
        }
    }

    private void RemoveActiveStatModifierByIdentity(UnitLogic target, string identityKey)
    {
        for (int i = activeStatModifiers.Count - 1; i >= 0; i--)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier != null && modifier.Target == target && modifier.IdentityKey == identityKey)
            {
                activeStatModifiers.RemoveAt(i);
            }
        }
    }

    private void CleanupDistanceAttackAmplifiers()
    {
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit != null)
            {
                unit.ClearDistanceAttackAmplifiers();
            }
        }
    }

    private void WarnInvalidKillStackConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID : "<unnamed KillStack>";
        if (warnedInvalidKillStackConfigs.Add(skillId))
        {
            Debug.LogWarning("[SkillRuntime] KillStack " + skillId + " " + message);
        }
    }

    private void WarnInvalidDistanceAttackConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID : "<unnamed DistanceAttackAmp>";
        if (warnedInvalidDistanceAttackConfigs.Add(skillId))
        {
            Debug.LogWarning("[SkillRuntime] DistanceAttackAmp " + skillId + " " + message);
        }
    }

    private static int RoundPositiveDamageBonus(float value)
    {
        return Mathf.Max(0, Mathf.FloorToInt(value + 0.5f));
    }

    private void ApplyFollowupProjectile(SkillDefinition skill, UnitLogic source, UnitLogic originalTarget, float firepowerAtCriticalHit)
    {
        if (source == null)
        {
            return;
        }

        float firepowerPercentage = EvaluateFormula(SingleFormulaParam(skill.EffectParams), source, 0f);
        source.TryLaunchFollowupProjectile(originalTarget, firepowerPercentage, firepowerAtCriticalHit);
    }

    private void ApplyAttributeModifier(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count < 2)
        {
            WarnInvalidAttributeConfigOnce(skill, "needs {AttributeName,Value,Duration,CalculationMode,MaxStacks}.");
            return;
        }

        string statName = parts[0];
        string amountFormula = parts[1];
        string durationFormula = parts.Count >= 3 ? parts[2] : null;
        if (!TryParseCalculationMode(parts.Count >= 4 ? parts[3] : null, out AttributeCalculationMode calculationMode))
        {
            WarnInvalidAttributeConfigOnce(skill, "has an unknown CalculationMode; use Flat, BasePercent, or MultiplierPercent.");
            return;
        }

        int maxStacks = parts.Count >= 5 ? ParseInt(parts[4], 0) : 1;
        if (maxStacks <= 0)
        {
            WarnInvalidAttributeConfigOnce(skill, "requires MaxStacks to be a positive integer.");
            return;
        }

        float sourceAmount = formulaContextMode == FormulaContextMode.Source ? EvaluateFormula(amountFormula, source, 0f) : 0f;
        float sourceDuration = formulaContextMode == FormulaContextMode.Source && durationFormula != null
            ? EvaluateFormula(durationFormula, source, -1f)
            : -1f;

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            float amount = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(amountFormula, formulaUnit, 0f)
                : sourceAmount;
            float duration = formulaContextMode == FormulaContextMode.Target && durationFormula != null
                ? EvaluateFormula(durationFormula, formulaUnit, -1f)
                : sourceDuration;

            if (!IsValidCombatDuration(duration))
            {
                WarnInvalidAttributeConfigOnce(skill, "requires Duration to be positive or exactly -1 for the whole battle.");
                continue;
            }

            if (!TryGetStat(target, statName, out _))
            {
                Debug.LogWarning("[SkillRuntime] Unknown stat '" + statName + "' in skill " + skill.SkillID + ".");
                continue;
            }

            string normalizedStatName = NormalizeKey(statName);
            string sourceKey = BuildStatModifierSourceKey(source, skill);
            string identityKey = sourceKey + "|" + normalizedStatName + "|" + GetSkillEffectIdentity(skill);
            ActiveStatModifier existing = FindActiveStatModifier(target, identityKey);
            if (existing == null)
            {
                existing = new ActiveStatModifier(
                    target,
                    normalizedStatName,
                    sourceKey,
                    identityKey,
                    calculationMode,
                    amount,
                    duration,
                    maxStacks,
                    GetOrCreateStatSkillOrder(sourceKey));
                activeStatModifiers.Add(existing);
            }
            else
            {
                existing.Reapply(calculationMode, amount, duration, maxStacks);
            }

            RebuildStat(target, normalizedStatName, true);
        }
    }

    private bool TryParseCalculationMode(string rawMode, out AttributeCalculationMode mode)
    {
        string normalized = NormalizeKey(rawMode);
        if (string.IsNullOrWhiteSpace(normalized) || normalized == "flat")
        {
            mode = AttributeCalculationMode.Flat;
            return true;
        }

        if (normalized == "basepercent")
        {
            mode = AttributeCalculationMode.BasePercent;
            return true;
        }

        if (normalized == "multiplierpercent")
        {
            mode = AttributeCalculationMode.MultiplierPercent;
            return true;
        }

        mode = AttributeCalculationMode.Flat;
        return false;
    }

    private static bool IsValidCombatDuration(float duration)
    {
        return duration > 0f || Mathf.Approximately(duration, -1f);
    }

    private void WarnInvalidAttributeConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed Attribute>";
        if (warnedInvalidAttributeConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] Attribute skill " + skillId + " " + message);
        }
    }

    private void ApplyArmorBreak(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count != 4)
        {
            WarnInvalidArmorBreakConfigOnce(skill, "requires {ArmorBreak,ArmorStat,Amount,Duration,MaxStacks}.");
            return;
        }

        string statName = NormalizeKey(parts[0]);
        if (statName != "basearmor" && statName != "armor" && statName != "bayonetarmor")
        {
            WarnInvalidArmorBreakConfigOnce(skill, "requires ArmorStat to be BaseArmor or BayonetArmor.");
            return;
        }

        string amountFormula = parts[1];
        string durationFormula = parts[2];
        int maxStacks = ParseInt(parts[3], 0);
        if (maxStacks <= 0)
        {
            WarnInvalidArmorBreakConfigOnce(skill, "requires MaxStacks to be a positive integer.");
            return;
        }

        float sourceAmount = formulaContextMode == FormulaContextMode.Source ? EvaluateFormula(amountFormula, source, 0f) : 0f;
        float sourceDuration = formulaContextMode == FormulaContextMode.Source ? EvaluateFormula(durationFormula, source, -1f) : -1f;
        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            float amount = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(amountFormula, formulaUnit, 0f)
                : sourceAmount;
            float duration = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(durationFormula, formulaUnit, -1f)
                : sourceDuration;
            if (amount <= 0f || !IsValidCombatDuration(duration))
            {
                WarnInvalidArmorBreakConfigOnce(skill, "requires a positive Amount and a Duration greater than 0 or exactly -1.");
                continue;
            }

            string sourceKey = BuildStatModifierSourceKey(source, skill);
            string identityKey = sourceKey + "|" + statName + "|" + GetSkillEffectIdentity(skill);
            ActiveArmorBreak existing = FindActiveArmorBreak(target, identityKey);
            if (existing == null)
            {
                activeArmorBreaks.Add(new ActiveArmorBreak(target, statName, identityKey, amount, duration, maxStacks));
            }
            else
            {
                existing.Reapply(amount, duration, maxStacks);
            }

            RebuildStat(target, statName);
        }
    }

    private ActiveArmorBreak FindActiveArmorBreak(UnitLogic target, string identityKey)
    {
        for (int i = 0; i < activeArmorBreaks.Count; i++)
        {
            ActiveArmorBreak armorBreak = activeArmorBreaks[i];
            if (armorBreak != null && armorBreak.Target == target && armorBreak.IdentityKey == identityKey)
            {
                return armorBreak;
            }
        }

        return null;
    }

    private void WarnInvalidArmorBreakConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed ArmorBreak>";
        if (warnedInvalidArmorBreakConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] ArmorBreak skill " + skillId + " " + message);
        }
    }

    private void ApplyResourceRecovery(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count < 2)
        {
            Debug.LogWarning("[SkillRuntime] EffectType 102 needs {BaseHp/Ammo,Value}: " + skill.SkillID);
            return;
        }

        string resourceName = NormalizeKey(parts[0]);
        string amountFormula = parts[1];
        int sourceAmount = formulaContextMode == FormulaContextMode.Source
            ? RoundAttributeToInt(EvaluateFormula(amountFormula, source, 0f))
            : 0;

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            int amount = formulaContextMode == FormulaContextMode.Target
                ? RoundAttributeToInt(EvaluateFormula(amountFormula, formulaUnit, 0f))
                : sourceAmount;
            if (amount <= 0)
            {
                continue;
            }

            if (resourceName == "basehp" || resourceName == "hp" || resourceName == "health")
            {
                target.currentHp = Mathf.Min(target.maxHp, target.currentHp + amount);
            }
            else if (resourceName == "ammo" || resourceName == "currentammo")
            {
                target.currentAmmo = Mathf.Min(target.maxAmmo, target.currentAmmo + amount);
            }
        }
    }

    private void ApplyDamageEffect(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, AttackDamageTrack damageTrack, FormulaContextMode formulaContextMode)
    {
        string amountFormula = SingleFormulaParam(skill.EffectParams);
        float sourceAmount = formulaContextMode == FormulaContextMode.Source ? EvaluateFormula(amountFormula, source, 0f) : 0f;

            float penetrationPercent = damageTrack == AttackDamageTrack.Bayonet ? source.bayonetPenPct : source.firePenPct;
            float flatPenetration = damageTrack == AttackDamageTrack.Bayonet ? source.bayonetPenFlat : source.firePenFlat;
        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null || !target.IsAlive)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            float amount = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(amountFormula, formulaUnit, 0f)
                : sourceAmount;
            if (amount > 0f)
            {
                target.ReceiveDamage(amount, penetrationPercent, flatPenetration, damageTrack, source);
            }
        }
    }

    private void ApplyTemporaryShield(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count != 2)
        {
            WarnInvalidTemporaryShieldConfigOnce(skill, "requires {Shield,ShieldFormula,DurationSeconds}.");
            return;
        }

        string shieldFormula = parts[0];
        string durationFormula = parts[1];
        int sourceShieldAmount = formulaContextMode == FormulaContextMode.Source
            ? RoundAttributeToInt(EvaluateFormula(shieldFormula, source, 0f))
            : 0;
        float sourceDuration = formulaContextMode == FormulaContextMode.Source
            ? EvaluateFormula(durationFormula, source, -1f)
            : -1f;

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            int shieldAmount = formulaContextMode == FormulaContextMode.Target
                ? RoundAttributeToInt(EvaluateFormula(shieldFormula, formulaUnit, 0f))
                : sourceShieldAmount;
            float duration = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(durationFormula, formulaUnit, -1f)
                : sourceDuration;
            if (shieldAmount <= 0)
            {
                WarnInvalidTemporaryShieldConfigOnce(skill, "requires a ShieldFormula that evaluates to a positive value.");
                continue;
            }

            if (duration != -1f && duration <= 0f)
            {
                WarnInvalidTemporaryShieldConfigOnce(skill, "requires DurationSeconds to evaluate to a positive value or -1 for the whole battle.");
                continue;
            }

            int shieldLayerId = target.AddTemporaryShield(shieldAmount);
            if (shieldLayerId > 0)
            {
                activeShields.Add(new ActiveShield(target, shieldLayerId, duration));
            }
        }
    }

    private void WarnInvalidTemporaryShieldConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed Shield>";
        if (warnedInvalidTemporaryShieldConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] Shield skill " + skillId + " " + message);
        }
    }

    private void ApplyRevive(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        List<string> parts = SplitTopLevel(skill.EffectParams);
        if (parts.Count != 3
            || !int.TryParse(CleanCell(parts[2]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxUses)
            || maxUses <= 0)
        {
            WarnInvalidReviveConfigOnce(skill, "requires {Revive,HpFormula,DelaySeconds,Uses} with a positive integer Uses.");
            return;
        }

        string hpFormula = parts[0];
        string delayFormula = parts[1];
        bool hasDeadTarget = false;
        for (int i = 0; i < targets.Count; i++)
        {
            if (targets[i] != null && !targets[i].IsAlive)
            {
                hasDeadTarget = true;
                break;
            }
        }

        if (!hasDeadTarget || !reviveChargeLedger.TryConsume(source, skill.SkillID, maxUses))
        {
            return;
        }

        int sourceHp = Mathf.Max(1, RoundAttributeToInt(EvaluateFormula(hpFormula, source, source.maxHp)));
        float sourceDelay = Mathf.Max(0f, EvaluateFormula(delayFormula, source, 0f));
        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null || target.IsAlive)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            int hp = formulaContextMode == FormulaContextMode.Target
                ? Mathf.Max(1, RoundAttributeToInt(EvaluateFormula(hpFormula, formulaUnit, formulaUnit.maxHp)))
                : sourceHp;
            float delay = formulaContextMode == FormulaContextMode.Target
                ? Mathf.Max(0f, EvaluateFormula(delayFormula, formulaUnit, 0f))
                : sourceDelay;

            if (delay <= 0f)
            {
                ReviveUnit(target, hp);
            }
            else
            {
                StartCoroutine(ReviveAfterDelay(target, hp, delay));
            }
        }
    }

    private IEnumerator ReviveAfterDelay(UnitLogic target, int hp, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (target != null && battleActive)
        {
            ReviveUnit(target, hp);
        }
    }

    private void ReviveUnit(UnitLogic target, int hp)
    {
        if (target == null)
        {
            return;
        }

        target.ReviveWithHp(hp);
        selfDestructTriggeredUnits.Remove(target);
    }

    private void WarnInvalidReviveConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed Revive>";
        if (warnedInvalidReviveConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] Revive skill " + skillId + " " + message);
        }
    }

    private bool SpawnSummonedUnit(UnitLogic source, UnitLogic anchor, string chessId, bool warnWhenNoCell = true)
    {
        if (source == null || UnitDataManager.Instance == null || GridManager.Instance == null)
        {
            return false;
        }

        if (!UnitDataManager.Instance.TryGetUnitData(chessId, out UnitLogicDataSO summonedData) || summonedData == null)
        {
            return false;
        }

        if (!TryFindSummonCell(anchor != null ? anchor : source, summonedData.SummonCellCapacity, out Vector2Int cell, out int stackIndex))
        {
            if (warnWhenNoCell)
            {
                Debug.LogWarning("[SkillRuntime] No available battlefield cell for summoned unit: " + chessId);
            }

            return false;
        }

        UnitLogic summoned = UnitDataManager.Instance.SpawnUnitOnBoard(chessId, Vector3.zero, source.faction);
        if (summoned == null)
        {
            return false;
        }

        GridManager.Instance.PlaceUnitOnBattlefield(summoned, cell);
        ApplySummonStackOffset(summoned, stackIndex, summonedData.SummonCellCapacity);
        summoned.SetFaction(source.faction);
        summoned.SetVeteran(false);
        summoned.SetSummoned(true);
        summoned.SetPositionLocked(true);
        summoned.ResetForBattle();
        summoned.SetCombatEnabled(GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentState == GameState.Battle);
        RegisterSummonedUnit(summoned);
        return true;
    }

    private void ResolveTargets(int targetType, UnitLogic source, UnitLogic eventTarget, List<UnitLogic> result)
    {
        result.Clear();
        if (source == null)
        {
            return;
        }

        switch (targetType)
        {
            case TargetSelf:
                AddUniqueUnit(result, source);
                break;
            case TargetAllDeployed:
                CollectFriendlyUnits(source, false, result);
                break;
            case TargetSameTraitAllies:
                CollectFriendlyUnits(source, true, scratchUnits);
                for (int i = 0; i < scratchUnits.Count; i++)
                {
                    if (scratchUnits[i] != source && SharesAnyTrait(source, scratchUnits[i]))
                    {
                        AddUniqueUnit(result, scratchUnits[i]);
                    }
                }
                break;
            case TargetAllSummons:
                CollectSummonedUnits(source.faction, result);
                break;
            case TargetAllOwned:
                CollectFriendlyUnits(source, true, result);
                break;
            case TargetNearbyAllies:
                CollectFriendlyUnits(source, true, scratchUnits);
                for (int i = 0; i < scratchUnits.Count; i++)
                {
                    UnitLogic unit = scratchUnits[i];
                    if (unit != null && unit != source && Vector2.Distance(source.transform.position, unit.transform.position) <= 1.5f)
                    {
                        AddUniqueUnit(result, unit);
                    }
                }
                break;
            case TargetNearestAlly:
                UnitLogic nearestAlly = FindNearestFriendly(source);
                AddUniqueUnit(result, nearestAlly);
                break;
            case TargetRandomAlly:
                UnitLogic randomAlly = FindRandomFriendly(source);
                AddUniqueUnit(result, randomAlly);
                break;
            case TargetCurrentAttackTarget:
                if (eventTarget != null && eventTarget.IsAlive && IsHostile(source, eventTarget))
                {
                    AddUniqueUnit(result, eventTarget);
                }
                break;
            case TargetAllEnemies:
                CollectEnemyUnits(source, result);
                break;
            case TargetAllUnits:
                CollectAllUnits(result);
                break;
            default:
                AddUniqueUnit(result, source);
                break;
        }
    }

    private void CollectActiveBattleUnits(List<UnitLogic> result)
    {
        result.Clear();
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (IsUsableSkillSource(unit) && (IsBattlefieldUnit(unit) || unit.IsSummoned))
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private void CollectFriendlyUnits(UnitLogic source, bool includeSummons, List<UnitLogic> result)
    {
        result.Clear();
        if (source == null)
        {
            return;
        }

        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit == null || !unit.IsAlive || unit.faction != source.faction)
            {
                continue;
            }

            if (unit.IsSummoned)
            {
                if (includeSummons)
                {
                    AddUniqueUnit(result, unit);
                }

                continue;
            }

            if (IsBattlefieldUnit(unit))
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private void CollectSummonedUnits(UnitFaction faction, List<UnitLogic> result)
    {
        result.Clear();
        for (int i = summonedUnits.Count - 1; i >= 0; i--)
        {
            UnitLogic unit = summonedUnits[i];
            if (unit == null)
            {
                summonedUnits.RemoveAt(i);
                continue;
            }

            if (unit.IsAlive && unit.faction == faction)
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private void CollectEnemyUnits(UnitLogic source, List<UnitLogic> result)
    {
        result.Clear();
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit != null && unit.IsAlive && IsHostile(source, unit) && (IsBattlefieldUnit(unit) || unit.IsSummoned))
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private void CollectAllUnits(List<UnitLogic> result)
    {
        result.Clear();
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit != null && unit.IsAlive && (IsBattlefieldUnit(unit) || unit.IsSummoned))
            {
                AddUniqueUnit(result, unit);
            }
        }
    }

    private UnitLogic FindNearestFriendly(UnitLogic source)
    {
        CollectFriendlyUnits(source, true, scratchUnits);
        UnitLogic nearest = null;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < scratchUnits.Count; i++)
        {
            UnitLogic unit = scratchUnits[i];
            if (unit == null || unit == source)
            {
                continue;
            }

            float distance = Vector2.Distance(source.transform.position, unit.transform.position);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = unit;
            }
        }

        return nearest;
    }

    private UnitLogic FindRandomFriendly(UnitLogic source)
    {
        CollectFriendlyUnits(source, true, scratchUnits);
        for (int i = scratchUnits.Count - 1; i >= 0; i--)
        {
            if (scratchUnits[i] == null || scratchUnits[i] == source)
            {
                scratchUnits.RemoveAt(i);
            }
        }

        return scratchUnits.Count > 0 ? scratchUnits[UnityEngine.Random.Range(0, scratchUnits.Count)] : null;
    }

    private bool SharesAnyTrait(UnitLogic source, UnitLogic candidate)
    {
        if (source == null || candidate == null)
        {
            return false;
        }

        IReadOnlyList<TraitSO> sourceTraits = source.RuntimeTraits;
        IReadOnlyList<TraitSO> candidateTraits = candidate.RuntimeTraits;
        for (int i = 0; i < sourceTraits.Count; i++)
        {
            TraitSO sourceTrait = sourceTraits[i];
            if (sourceTrait == null)
            {
                continue;
            }

            for (int j = 0; j < candidateTraits.Count; j++)
            {
                if (candidateTraits[j] == sourceTrait)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool IsHostile(UnitLogic source, UnitLogic candidate)
    {
        if (source == null || candidate == null || source.faction == UnitFaction.Neutral || candidate.faction == UnitFaction.Neutral)
        {
            return false;
        }

        return source.faction != candidate.faction;
    }

    private bool IsUsableSkillSource(UnitLogic unit)
    {
        return unit != null && unit.IsAlive && unit.gameObject.activeInHierarchy;
    }

    private bool IsBattlefieldUnit(UnitLogic unit)
    {
        if (unit == null)
        {
            return false;
        }

        GridManager gridManager = GridManager.Instance;
        if (gridManager == null || gridManager.battlefieldContainer == null)
        {
            return unit.HasGridPosition;
        }

        return unit.transform.parent == gridManager.battlefieldContainer;
    }

    private bool TryFindSummonCell(UnitLogic anchor, int summonCellCapacity, out Vector2Int cell, out int stackIndex)
    {
        cell = Vector2Int.zero;
        stackIndex = 0;
        GridManager gridManager = GridManager.Instance;
        if (gridManager == null)
        {
            return false;
        }

        Vector2Int origin = anchor != null && anchor.HasGridPosition
            ? anchor.GridPosition
            : BoardLayout.StrategicLineCenter;

        for (int radius = 0; radius <= 4; radius++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int x = -radius; x <= radius; x++)
                {
                    if (Mathf.Abs(x) != radius && Mathf.Abs(y) != radius)
                    {
                        continue;
                    }

                    Vector2Int candidate = new Vector2Int(origin.x + x, origin.y + y);
                    if (gridManager.IsInsideBattlefield(candidate)
                        && TryGetSummonStackIndex(candidate, summonCellCapacity, out int candidateStackIndex))
                    {
                        cell = candidate;
                        stackIndex = candidateStackIndex;
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private bool TryGetSummonStackIndex(Vector2Int cell, int summonCellCapacity, out int stackIndex)
    {
        stackIndex = 0;
        int maxCellCapacity = Mathf.Max(1, summonCellCapacity);
        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit == null || !unit.IsAlive || !IsBattlefieldUnit(unit) || !unit.HasGridPosition)
            {
                continue;
            }

            if (unit.GridPosition == cell)
            {
                if (!unit.IsSummoned)
                {
                    return false;
                }

                stackIndex++;
            }
        }

        return stackIndex < maxCellCapacity;
    }

    private void ApplySummonStackOffset(UnitLogic summoned, int stackIndex, int summonCellCapacity)
    {
        if (summoned == null || summonCellCapacity <= 1)
        {
            return;
        }

        int columnCount = Mathf.CeilToInt(Mathf.Sqrt(summonCellCapacity));
        int row = stackIndex / columnCount;
        int column = stackIndex % columnCount;
        float spacing = 0.24f;
        float offsetX = (column - (columnCount - 1) * 0.5f) * spacing;
        float offsetY = (row - (columnCount - 1) * 0.5f) * spacing;
        summoned.transform.localPosition += new Vector3(offsetX, offsetY, 0f);
    }

    private string BuildStatModifierSourceKey(UnitLogic source, SkillDefinition skill)
    {
        int sourceId = source != null ? source.GetInstanceID() : 0;
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID)
            ? skill.SkillID.Trim()
            : "<unnamed>";
        return sourceId + "|" + skillId;
    }

    private string GetSkillEffectIdentity(SkillDefinition skill)
    {
        if (skill == null)
        {
            return "<unnamed-effect>";
        }

        if (!string.IsNullOrWhiteSpace(skill.EffectId))
        {
            return skill.EffectId.Trim();
        }

        return skill.EffectParams ?? string.Empty;
    }

    private int GetOrCreateStatSkillOrder(string sourceKey)
    {
        string normalizedKey = sourceKey ?? string.Empty;
        if (!statSkillOrderBySourceKey.TryGetValue(normalizedKey, out int order))
        {
            order = nextStatModifierOrder++;
            statSkillOrderBySourceKey[normalizedKey] = order;
        }

        return order;
    }

    private ActiveStatModifier FindActiveStatModifier(UnitLogic target, string identityKey)
    {
        for (int i = 0; i < activeStatModifiers.Count; i++)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier != null && modifier.Target == target && modifier.IdentityKey == identityKey)
            {
                return modifier;
            }
        }

        return null;
    }

    private float GetBattleBaseStat(UnitLogic unit, string normalizedStatName)
    {
        if (unit == null)
        {
            return 0f;
        }

        if (!battleBaseStatsByUnit.TryGetValue(unit, out Dictionary<string, float> stats))
        {
            stats = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            battleBaseStatsByUnit[unit] = stats;
        }

        if (!stats.TryGetValue(normalizedStatName, out float value))
        {
            TryGetStat(unit, normalizedStatName, out value);
            stats[normalizedStatName] = value;
        }

        return value;
    }

    private void RebuildStat(UnitLogic target, string normalizedStatName, bool grantCurrentResourceIncrease = false)
    {
        if (target == null || string.IsNullOrWhiteSpace(normalizedStatName))
        {
            return;
        }

        float battleBase = GetBattleBaseStat(target, normalizedStatName);
        List<CombatAttributeSkill> skills = new List<CombatAttributeSkill>();
        Dictionary<string, List<CombatAttributeContribution>> contributionsBySkill = new Dictionary<string, List<CombatAttributeContribution>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, int> orderBySkill = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        List<string> skillOrder = new List<string>();

        for (int i = 0; i < activeStatModifiers.Count; i++)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier == null || modifier.Target != target || modifier.StatName != normalizedStatName)
            {
                continue;
            }

            if (!contributionsBySkill.TryGetValue(modifier.SourceKey, out List<CombatAttributeContribution> contributions))
            {
                contributions = new List<CombatAttributeContribution>();
                contributionsBySkill[modifier.SourceKey] = contributions;
                orderBySkill[modifier.SourceKey] = modifier.Order;
                skillOrder.Add(modifier.SourceKey);
            }
            else if (modifier.Order < orderBySkill[modifier.SourceKey])
            {
                orderBySkill[modifier.SourceKey] = modifier.Order;
            }

            contributions.Add(new CombatAttributeContribution(
                modifier.CalculationMode,
                modifier.SnapshotAmount * modifier.StackCount));
        }

        skillOrder.Sort((left, right) => orderBySkill[left].CompareTo(orderBySkill[right]));

        for (int i = 0; i < skillOrder.Count; i++)
        {
            string skillKey = skillOrder[i];
            skills.Add(new CombatAttributeSkill(skillKey, contributionsBySkill[skillKey].ToArray()));
        }

        float result;
        if (normalizedStatName == "basearmor" || normalizedStatName == "armor" || normalizedStatName == "bayonetarmor")
        {
            float armorBreak = 0f;
            for (int i = 0; i < activeArmorBreaks.Count; i++)
            {
                ActiveArmorBreak activeArmorBreak = activeArmorBreaks[i];
                if (activeArmorBreak != null
                    && activeArmorBreak.Target == target
                    && activeArmorBreak.StatName == normalizedStatName)
                {
                    armorBreak += activeArmorBreak.SnapshotAmount * activeArmorBreak.StackCount;
                }
            }

            result = CombatRuleCalculator.ResolveArmor(battleBase, skills, armorBreak);
        }
        else
        {
            GetStatLegalRange(normalizedStatName, out float minimum, out float maximum);
            result = CombatRuleCalculator.ResolveAttribute(
                battleBase,
                skills,
                IsIntegerStat(normalizedStatName),
                minimum,
                maximum);
        }

        TrySetStat(target, normalizedStatName, result, grantCurrentResourceIncrease);
        UnitDetailPanelUI.ResolveInstance()?.RefreshIfShowing(target);
    }

    private static bool IsIntegerStat(string normalizedStatName)
    {
        switch (normalizedStatName)
        {
            case "basehp":
            case "maxhp":
            case "hp":
            case "basearmor":
            case "armor":
            case "bayonetarmor":
            case "firedamage":
            case "damage":
            case "firerange":
            case "attackrange":
            case "ammo":
            case "maxammo":
            case "currentammo":
            case "ammospeed":
            case "damageaoe":
            case "bayonetdamage":
            case "bayonetrange":
            case "threatvalue":
                return true;
            default:
                return false;
        }
    }

    private static void GetStatLegalRange(string normalizedStatName, out float minimum, out float maximum)
    {
        minimum = 0f;
        maximum = float.PositiveInfinity;
        switch (normalizedStatName)
        {
            case "basehp":
            case "maxhp":
            case "hp":
            case "ammospeed":
                minimum = 1f;
                break;
            case "firespeed":
            case "attackspeed":
            case "bayonetspeed":
                minimum = 0.01f;
                break;
            case "critrate":
                maximum = 1f;
                break;
            case "critdamage":
                minimum = 1f;
                break;
        }
    }

    private bool TryApplyStatDelta(UnitLogic unit, string statName, float delta)
    {
        if (!TryGetStat(unit, statName, out float current))
        {
            return false;
        }

        return TrySetStat(unit, statName, current + delta);
    }

    private bool TryGetStat(UnitLogic unit, string statName, out float value)
    {
        value = 0f;
        if (unit == null)
        {
            return false;
        }

        switch (NormalizeKey(statName))
        {
            case "basehp":
            case "maxhp":
            case "hp":
                value = unit.maxHp;
                return true;
            case "currenthp":
            case "currenthealth":
                value = unit.CurrentHp;
                return true;
            case "basearmor":
            case "armor":
                value = unit.armor;
                return true;
            case "bayonetarmor":
                value = unit.bayonetArmor;
                return true;
            case "critrate":
                value = unit.critRate;
                return true;
            case "critdamage":
                value = unit.critDamage;
                return true;
            case "firedamage":
            case "damage":
                value = unit.fireDamage;
                return true;
            case "firerate":
                value = unit.fireRate;
                return true;
            case "firespeed":
            case "attackspeed":
                value = unit.fireSpeed;
                return true;
            case "firerange":
            case "attackrange":
                value = unit.fireRange;
                return true;
            case "ammo":
            case "maxammo":
                value = unit.maxAmmo;
                return true;
            case "currentammo":
                value = unit.currentAmmo;
                return true;
            case "ammospeed":
                value = unit.ammoSpeed;
                return true;
            case "firepenpct":
                value = unit.firePenPct;
                return true;
            case "firepenflat":
                value = unit.firePenFlat;
                return true;
            case "damageaoe":
                value = unit.damageAoe;
                return true;
            case "bayonetdamage":
                value = unit.bayonetDamage;
                return true;
            case "bayonetspeed":
                value = unit.bayonetSpeed;
                return true;
            case "bayonetrange":
                value = unit.bayonetRange;
                return true;
            case "bayonetpenpct":
                value = unit.bayonetPenPct;
                return true;
            case "bayonetpenflat":
                value = unit.bayonetPenFlat;
                return true;
            case "movespeed":
                value = unit.moveSpeed;
                return true;
            case "capturespeed":
                value = unit.captureSpeed;
                return true;
            case "threatvalue":
                value = unit.threatValue;
                return true;
            default:
                return false;
        }
    }

    private bool TrySetStat(UnitLogic unit, string statName, float value, bool grantCurrentResourceIncrease = true)
    {
        if (unit == null)
        {
            return false;
        }

        switch (NormalizeKey(statName))
        {
            case "basehp":
            case "maxhp":
            case "hp":
                int previousMaxHp = unit.maxHp;
                int nextMaxHp = Mathf.Max(1, RoundAttributeToInt(value));
                unit.maxHp = nextMaxHp;
                if (grantCurrentResourceIncrease && nextMaxHp > previousMaxHp)
                {
                    unit.currentHp = Mathf.Min(nextMaxHp, unit.CurrentHp + (nextMaxHp - previousMaxHp));
                }
                else if (unit.currentHp > nextMaxHp)
                {
                    unit.currentHp = nextMaxHp;
                }
                return true;
            case "basearmor":
            case "armor":
                unit.armor = RoundAttributeToInt(value);
                return true;
            case "bayonetarmor":
                unit.bayonetArmor = RoundAttributeToInt(value);
                return true;
            case "critrate":
                unit.critRate = value;
                return true;
            case "critdamage":
                unit.critDamage = value;
                return true;
            case "firedamage":
            case "damage":
                unit.fireDamage = RoundAttributeToInt(value);
                return true;
            case "firerate":
                unit.fireRate = value;
                return true;
            case "firespeed":
            case "attackspeed":
                unit.fireSpeed = value;
                return true;
            case "firerange":
            case "attackrange":
                unit.fireRange = RoundAttributeToInt(value);
                return true;
            case "ammo":
            case "maxammo":
                int previousMaxAmmo = unit.maxAmmo;
                int nextMaxAmmo = Mathf.Max(0, RoundAttributeToInt(value));
                unit.maxAmmo = nextMaxAmmo;
                if (grantCurrentResourceIncrease && nextMaxAmmo > previousMaxAmmo)
                {
                    unit.currentAmmo = Mathf.Min(nextMaxAmmo, unit.currentAmmo + (nextMaxAmmo - previousMaxAmmo));
                }
                else if (unit.currentAmmo > nextMaxAmmo)
                {
                    unit.currentAmmo = nextMaxAmmo;
                }
                return true;
            case "currentammo":
                unit.currentAmmo = RoundAttributeToInt(value);
                return true;
            case "ammospeed":
                unit.ammoSpeed = RoundAttributeToInt(value);
                return true;
            case "firepenpct":
                unit.firePenPct = value;
                return true;
            case "firepenflat":
                unit.firePenFlat = value;
                return true;
            case "damageaoe":
                unit.damageAoe = RoundAttributeToInt(value);
                return true;
            case "bayonetdamage":
                unit.bayonetDamage = RoundAttributeToInt(value);
                return true;
            case "bayonetspeed":
                unit.bayonetSpeed = value;
                return true;
            case "bayonetrange":
                unit.bayonetRange = RoundAttributeToInt(value);
                return true;
            case "bayonetpenpct":
                unit.bayonetPenPct = value;
                return true;
            case "bayonetpenflat":
                unit.bayonetPenFlat = value;
                return true;
            case "movespeed":
                unit.moveSpeed = value;
                return true;
            case "capturespeed":
                unit.captureSpeed = value;
                return true;
            case "threatvalue":
                unit.threatValue = RoundAttributeToInt(value);
                return true;
            default:
                return false;
        }
    }

    private static int RoundAttributeToInt(float value)
    {
        return (int)CombatRuleCalculator.RoundMidpointAwayFromZero(value);
    }

    private float EvaluateFormula(string formula, UnitLogic source, float fallback)
    {
        string cleaned = StripOuterBraces(formula);
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return fallback;
        }

        FormulaParser parser = new FormulaParser(cleaned, name =>
        {
            if (TryGetStat(source, name, out float value))
            {
                return value;
            }

            return 0f;
        });

        return parser.TryEvaluate(out float result) ? result : fallback;
    }

    private UnitLogic GetFormulaContextUnit(FormulaContextMode formulaContextMode, UnitLogic source, UnitLogic target)
    {
        return formulaContextMode == FormulaContextMode.Target && target != null ? target : source;
    }

    private string SingleFormulaParam(string effectParams)
    {
        List<string> parts = SplitTopLevel(effectParams);
        return parts.Count > 0 ? parts[0] : effectParams;
    }

    private void TickTimedRuntimeEffects(float deltaTime)
    {
        scratchStatRebuildTargets.Clear();
        scratchStatRebuildNames.Clear();
        for (int i = activeStatModifiers.Count - 1; i >= 0; i--)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier == null || modifier.Target == null)
            {
                activeStatModifiers.RemoveAt(i);
                continue;
            }

            if (modifier.IsPermanentForBattle)
            {
                continue;
            }

            modifier.RemainingSeconds -= deltaTime;
            if (modifier.RemainingSeconds <= 0f)
            {
                activeStatModifiers.RemoveAt(i);
                QueueStatRebuild(modifier.Target, modifier.StatName);
            }
        }

        for (int i = activeArmorBreaks.Count - 1; i >= 0; i--)
        {
            ActiveArmorBreak armorBreak = activeArmorBreaks[i];
            if (armorBreak == null || armorBreak.Target == null)
            {
                activeArmorBreaks.RemoveAt(i);
                continue;
            }

            if (armorBreak.IsPermanentForBattle)
            {
                continue;
            }

            armorBreak.RemainingSeconds -= deltaTime;
            if (armorBreak.RemainingSeconds <= 0f)
            {
                activeArmorBreaks.RemoveAt(i);
                QueueStatRebuild(armorBreak.Target, armorBreak.StatName);
            }
        }

        for (int i = 0; i < scratchStatRebuildTargets.Count; i++)
        {
            RebuildStat(scratchStatRebuildTargets[i], scratchStatRebuildNames[i]);
        }

        for (int i = activeShields.Count - 1; i >= 0; i--)
        {
            ActiveShield shield = activeShields[i];
            if (shield == null || shield.Target == null)
            {
                activeShields.RemoveAt(i);
                continue;
            }

            if (shield.IsPermanentForBattle)
            {
                continue;
            }

            shield.RemainingSeconds -= deltaTime;
            if (shield.RemainingSeconds <= 0f)
            {
                shield.Target.RemoveTemporaryShieldLayer(shield.LayerId);
                activeShields.RemoveAt(i);
            }
        }
    }

    private void QueueStatRebuild(UnitLogic target, string statName)
    {
        if (target == null || string.IsNullOrWhiteSpace(statName))
        {
            return;
        }

        for (int i = 0; i < scratchStatRebuildTargets.Count; i++)
        {
            if (scratchStatRebuildTargets[i] == target
                && string.Equals(scratchStatRebuildNames[i], statName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        scratchStatRebuildTargets.Add(target);
        scratchStatRebuildNames.Add(statName);
    }

    private void CleanupRuntimeEffects()
    {
        List<UnitLogic> affectedTargets = new List<UnitLogic>();
        List<string> affectedStats = new List<string>();
        for (int i = activeStatModifiers.Count - 1; i >= 0; i--)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier != null && modifier.Target != null)
            {
                bool alreadyQueued = false;
                for (int requestIndex = 0; requestIndex < affectedTargets.Count; requestIndex++)
                {
                    if (affectedTargets[requestIndex] == modifier.Target && affectedStats[requestIndex] == modifier.StatName)
                    {
                        alreadyQueued = true;
                        break;
                    }
                }

                if (!alreadyQueued)
                {
                    affectedTargets.Add(modifier.Target);
                    affectedStats.Add(modifier.StatName);
                }
            }
        }

        for (int i = activeArmorBreaks.Count - 1; i >= 0; i--)
        {
            ActiveArmorBreak armorBreak = activeArmorBreaks[i];
            if (armorBreak == null || armorBreak.Target == null)
            {
                continue;
            }

            bool alreadyQueued = false;
            for (int requestIndex = 0; requestIndex < affectedTargets.Count; requestIndex++)
            {
                if (affectedTargets[requestIndex] == armorBreak.Target && affectedStats[requestIndex] == armorBreak.StatName)
                {
                    alreadyQueued = true;
                    break;
                }
            }

            if (!alreadyQueued)
            {
                affectedTargets.Add(armorBreak.Target);
                affectedStats.Add(armorBreak.StatName);
            }
        }

        activeStatModifiers.Clear();
        activeArmorBreaks.Clear();
        for (int i = 0; i < affectedTargets.Count; i++)
        {
            RebuildStat(affectedTargets[i], affectedStats[i]);
        }

        for (int i = activeShields.Count - 1; i >= 0; i--)
        {
            ActiveShield shield = activeShields[i];
            if (shield != null && shield.Target != null)
            {
                shield.Target.RemoveTemporaryShieldLayer(shield.LayerId);
            }
        }

        activeShields.Clear();
    }

    private void ClearSummonedUnits()
    {
        for (int i = summonedUnits.Count - 1; i >= 0; i--)
        {
            UnitLogic unit = summonedUnits[i];
            if (unit != null)
            {
                Destroy(unit.gameObject);
            }
        }

        summonedUnits.Clear();
    }

    private void CleanupNullRuntimeBooks()
    {
        scratchUnits.Clear();
        foreach (KeyValuePair<UnitLogic, UnitSkillRuntime> pair in runtimeByUnit)
        {
            if (pair.Key == null)
            {
                scratchUnits.Add(pair.Key);
            }
        }

        for (int i = 0; i < scratchUnits.Count; i++)
        {
            runtimeByUnit.Remove(scratchUnits[i]);
        }
    }

    private int ReadTriggerKind(SkillDefinition skill)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.TriggerType : string.Empty);
        return parts.Count > 0 ? ParseInt(parts[0], TriggerBattleStart) : TriggerBattleStart;
    }

    private float ReadTriggerNumber(SkillDefinition skill, float fallback)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.TriggerType : string.Empty);
        return parts.Count > 1 ? ParseFloat(parts[1], fallback) : fallback;
    }

    private static int FindHeaderRow(List<List<string>> rows, string requiredField)
    {
        string normalizedRequired = NormalizeKey(requiredField);
        int limit = Mathf.Min(8, rows.Count);
        for (int rowIndex = 0; rowIndex < limit; rowIndex++)
        {
            List<string> row = rows[rowIndex];
            for (int colIndex = 0; colIndex < row.Count; colIndex++)
            {
                if (NormalizeKey(row[colIndex]) == normalizedRequired)
                {
                    return rowIndex;
                }
            }
        }

        return -1;
    }

    private static Dictionary<string, int> BuildSkillColumnIndex(List<string> headerRow)
    {
        Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string[] fields = { "SkillID", "TargetType", "TriggerType", "EffectType", "EffectParams" };
        for (int i = 0; i < headerRow.Count; i++)
        {
            string normalized = NormalizeKey(headerRow[i]);
            for (int fieldIndex = 0; fieldIndex < fields.Length; fieldIndex++)
            {
                if (normalized == NormalizeKey(fields[fieldIndex]) && !result.ContainsKey(fields[fieldIndex]))
                {
                    result[fields[fieldIndex]] = i;
                }
            }

            if (normalized == "effecttpye" && !result.ContainsKey("EffectType"))
            {
                result["EffectType"] = i;
            }
        }

        for (int i = 0; i < fields.Length; i++)
        {
            if (!result.ContainsKey(fields[i]))
            {
                result[fields[i]] = i;
            }
        }

        return result;
    }

    private static string GetCell(List<string> row, Dictionary<string, int> columns, string fieldName)
    {
        if (row == null || columns == null || !columns.TryGetValue(fieldName, out int columnIndex))
        {
            return string.Empty;
        }

        return columnIndex >= 0 && columnIndex < row.Count ? CleanCell(row[columnIndex]) : string.Empty;
    }

    private static bool IsRowEmpty(List<string> row)
    {
        if (row == null)
        {
            return true;
        }

        for (int i = 0; i < row.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(CleanCell(row[i])))
            {
                return false;
            }
        }

        return true;
    }

    private static List<string> SplitTopLevel(string value)
    {
        List<string> result = new List<string>();
        string inner = StripOuterBraces(value);
        if (string.IsNullOrWhiteSpace(inner))
        {
            return result;
        }

        StringBuilder current = new StringBuilder();
        int braceDepth = 0;
        int parenDepth = 0;
        for (int i = 0; i < inner.Length; i++)
        {
            char c = inner[i];
            if (c == '{' || c == '[')
            {
                braceDepth++;
            }
            else if ((c == '}' || c == ']') && braceDepth > 0)
            {
                braceDepth--;
            }
            else if (c == '(')
            {
                parenDepth++;
            }
            else if (c == ')' && parenDepth > 0)
            {
                parenDepth--;
            }

            if (braceDepth == 0 && parenDepth == 0 && IsTopLevelSeparator(c))
            {
                result.Add(CleanCell(current.ToString()));
                current.Length = 0;
                continue;
            }

            current.Append(c);
        }

        result.Add(CleanCell(current.ToString()));
        return result;
    }

    private static string JoinParams(List<string> parts, int startIndex)
    {
        if (parts == null || startIndex >= parts.Count)
        {
            return string.Empty;
        }

        StringBuilder builder = new StringBuilder();
        for (int i = Mathf.Max(0, startIndex); i < parts.Count; i++)
        {
            if (builder.Length > 0)
            {
                builder.Append(',');
            }

            builder.Append(parts[i]);
        }

        return builder.ToString();
    }

    private static bool IsTopLevelSeparator(char value)
    {
        return value == ',' || value == ';' || value == '|' || value == '\uFF0C' || value == '\uFF1B' || value == '\u3001';
    }

    private static string StripOuterBraces(string value)
    {
        string cleaned = CleanCell(value);
        while (cleaned.Length >= 2
            && ((cleaned[0] == '{' && cleaned[cleaned.Length - 1] == '}')
                || (cleaned[0] == '[' && cleaned[cleaned.Length - 1] == ']')))
        {
            cleaned = cleaned.Substring(1, cleaned.Length - 2).Trim();
        }

        return cleaned;
    }

    private static int ParseInt(string value, int fallback)
    {
        string cleaned = CleanCell(value);
        if (int.TryParse(cleaned, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result))
        {
            return result;
        }

        if (float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatValue))
        {
            return Mathf.RoundToInt(floatValue);
        }

        return fallback;
    }

    private static float ParseFloat(string value, float fallback)
    {
        string cleaned = CleanCell(value);
        return float.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out float result) ? result : fallback;
    }

    private static string CleanCell(string value)
    {
        if (value == null)
        {
            return string.Empty;
        }

        return value.Replace("\uFEFF", string.Empty).Replace("\u00A0", string.Empty).Replace("\\xa0", string.Empty).Trim();
    }

    private static string NormalizeKey(string value)
    {
        return CleanCell(value)
            .Replace("_", string.Empty)
            .Replace("-", string.Empty)
            .Replace(" ", string.Empty)
            .ToLowerInvariant();
    }

    private void AddUniqueUnit(List<UnitLogic> units, UnitLogic unit)
    {
        if (units == null || unit == null || units.Contains(unit))
        {
            return;
        }

        units.Add(unit);
    }

    private void WarnMissingSkillIdOnce(string skillId, UnitLogic unit)
    {
        if (warnedMissingSkillIds.Contains(skillId))
        {
            return;
        }

        warnedMissingSkillIds.Add(skillId);
        Debug.LogWarning("[SkillRuntime] Cannot find SkillID '" + skillId + "' for " + (unit != null ? unit.GetDisplayName() : "unit") + ".");
    }

    private void WarnMissingSkillIdOnce(string skillId, string context)
    {
        if (warnedMissingSkillIds.Contains(skillId))
        {
            return;
        }

        warnedMissingSkillIds.Add(skillId);
        Debug.LogWarning("[SkillRuntime] Cannot find SkillID '" + skillId + "' for " + (string.IsNullOrWhiteSpace(context) ? "trait tier" : context) + ".");
    }

    private void WarnUnsupportedEffectOnce(SkillDefinition skill, string message)
    {
        string key = skill != null ? skill.SkillID + "_" + skill.EffectType : message;
        if (warnedUnsupportedEffects.Contains(key))
        {
            return;
        }

        warnedUnsupportedEffects.Add(key);
        Debug.LogWarning("[SkillRuntime] " + message + " SkillID=" + (skill != null ? skill.SkillID : "unknown"));
    }

    private sealed class SkillDefinition
    {
        public string SkillID;
        public string EffectId;
        public int TargetType;
        public string TriggerType;
        public int EffectType;
        public string EffectParams;
    }

    private sealed class TraitSkillRuntime
    {
        public readonly ActiveTraitTierModel ActiveTier;
        public readonly List<SkillDefinition> SkillDefinitions;
        public readonly List<UnitLogic> QualifyingUnits;
        private readonly Dictionary<string, float> periodicTimes = new Dictionary<string, float>();
        private readonly Dictionary<string, int> eventCounts = new Dictionary<string, int>();

        public TraitSkillRuntime(ActiveTraitTierModel activeTier, List<SkillDefinition> skillDefinitions)
        {
            ActiveTier = activeTier;
            SkillDefinitions = skillDefinitions ?? new List<SkillDefinition>();
            QualifyingUnits = activeTier != null && activeTier.QualifyingUnits != null
                ? new List<UnitLogic>(activeTier.QualifyingUnits)
                : new List<UnitLogic>();
        }

        public float AddPeriodicTime(string key, float deltaTime)
        {
            periodicTimes.TryGetValue(key, out float time);
            time += deltaTime;
            periodicTimes[key] = time;
            return time;
        }

        public void SetPeriodicTime(string key, float value)
        {
            periodicTimes[key] = Mathf.Max(0f, value);
        }

        public bool IsQualifyingUnit(UnitLogic unit)
        {
            return unit != null && QualifyingUnits.Contains(unit);
        }

        public int IncrementEventCount(SkillDefinition skill, int triggerType, UnitLogic eventSource)
        {
            string key = GetEventKey(skill, triggerType, eventSource);
            eventCounts.TryGetValue(key, out int count);
            count++;
            eventCounts[key] = count;
            return count;
        }

        private string GetEventKey(SkillDefinition skill, int triggerType, UnitLogic eventSource)
        {
            string skillId = skill != null ? skill.SkillID : string.Empty;
            int sourceId = eventSource != null ? eventSource.GetInstanceID() : 0;
            return skillId + "_" + triggerType + "_" + sourceId;
        }
    }

    private sealed class UnitSkillRuntime
    {
        public readonly UnitLogic Owner;
        public readonly List<SkillDefinition> SkillDefinitions;
        private readonly Dictionary<string, int> triggerCounts = new Dictionary<string, int>();
        private readonly Dictionary<string, float> periodicTimes = new Dictionary<string, float>();

        public UnitSkillRuntime(UnitLogic owner, List<SkillDefinition> skillDefinitions)
        {
            Owner = owner;
            SkillDefinitions = skillDefinitions ?? new List<SkillDefinition>();
        }

        public int GetAndIncrementCount(string key)
        {
            triggerCounts.TryGetValue(key, out int count);
            count++;
            triggerCounts[key] = count;
            return count;
        }

        public float AddPeriodicTime(string key, float deltaTime)
        {
            periodicTimes.TryGetValue(key, out float time);
            time += deltaTime;
            periodicTimes[key] = time;
            return time;
        }

        public void SetPeriodicTime(string key, float value)
        {
            periodicTimes[key] = Mathf.Max(0f, value);
        }
    }

    private sealed class ActiveStatModifier
    {
        public readonly UnitLogic Target;
        public readonly string StatName;
        public readonly string SourceKey;
        public readonly string IdentityKey;
        public readonly int Order;
        public AttributeCalculationMode CalculationMode;
        public float SnapshotAmount;
        public int StackCount;
        public int MaxStacks;
        public float RemainingSeconds;
        public bool IsPermanentForBattle => Mathf.Approximately(RemainingSeconds, -1f);

        public ActiveStatModifier(
            UnitLogic target,
            string statName,
            string sourceKey,
            string identityKey,
            AttributeCalculationMode calculationMode,
            float snapshotAmount,
            float duration,
            int maxStacks,
            int order)
        {
            Target = target;
            StatName = statName;
            SourceKey = sourceKey;
            IdentityKey = identityKey;
            CalculationMode = calculationMode;
            SnapshotAmount = snapshotAmount;
            RemainingSeconds = duration;
            MaxStacks = Mathf.Max(1, maxStacks);
            StackCount = 1;
            Order = order;
        }

        public void Reapply(AttributeCalculationMode calculationMode, float snapshotAmount, float duration, int maxStacks)
        {
            CalculationMode = calculationMode;
            SnapshotAmount = snapshotAmount;
            MaxStacks = Mathf.Max(1, maxStacks);
            StackCount = Mathf.Min(StackCount + 1, MaxStacks);
            RemainingSeconds = duration;
        }
    }

    private sealed class ActiveShield
    {
        public readonly UnitLogic Target;
        public readonly int LayerId;
        public float RemainingSeconds;
        public bool IsPermanentForBattle => RemainingSeconds < 0f;

        public ActiveShield(UnitLogic target, int layerId, float duration)
        {
            Target = target;
            LayerId = layerId;
            RemainingSeconds = duration;
        }
    }

    private sealed class ActiveArmorBreak
    {
        public readonly UnitLogic Target;
        public readonly string StatName;
        public readonly string IdentityKey;
        public float SnapshotAmount;
        public int StackCount;
        public int MaxStacks;
        public float RemainingSeconds;
        public bool IsPermanentForBattle => Mathf.Approximately(RemainingSeconds, -1f);

        public ActiveArmorBreak(UnitLogic target, string statName, string identityKey, float snapshotAmount, float duration, int maxStacks)
        {
            Target = target;
            StatName = statName;
            IdentityKey = identityKey;
            SnapshotAmount = Mathf.Max(0f, snapshotAmount);
            RemainingSeconds = duration;
            MaxStacks = Mathf.Max(1, maxStacks);
            StackCount = 1;
        }

        public void Reapply(float snapshotAmount, float duration, int maxStacks)
        {
            SnapshotAmount = Mathf.Max(0f, snapshotAmount);
            MaxStacks = Mathf.Max(1, maxStacks);
            StackCount = Mathf.Min(StackCount + 1, MaxStacks);
            RemainingSeconds = duration;
        }
    }

    private sealed class KillStackRuntime
    {
        public readonly UnitLogic Source;
        public readonly string SourceKey;
        public readonly string FireModifierIdentity;
        public readonly string BayonetModifierIdentity;
        public readonly float FireBonusPerStack;
        public readonly float BayonetBonusPerStack;
        public readonly int MaxStacks;
        public readonly AttributeCalculationMode CalculationMode;
        public int StackCount;

        public KillStackRuntime(
            UnitLogic source,
            string skillId,
            float fireBonusPerStack,
            float bayonetBonusPerStack,
            int maxStacks,
            AttributeCalculationMode calculationMode)
        {
            Source = source;
            SourceKey = (source != null ? source.GetInstanceID() : 0) + "|" + (skillId ?? "KillStack");
            FireModifierIdentity = SourceKey + "|firedamage|KillStack";
            BayonetModifierIdentity = SourceKey + "|bayonetdamage|KillStack";
            FireBonusPerStack = Mathf.Max(0f, fireBonusPerStack);
            BayonetBonusPerStack = Mathf.Max(0f, bayonetBonusPerStack);
            MaxStacks = Mathf.Max(1, maxStacks);
            CalculationMode = calculationMode;
        }
    }

    private sealed class FormulaParser
    {
        private readonly string text;
        private readonly Func<string, float> resolveIdentifier;
        private int index;

        public FormulaParser(string text, Func<string, float> resolveIdentifier)
        {
            this.text = text ?? string.Empty;
            this.resolveIdentifier = resolveIdentifier;
        }

        public bool TryEvaluate(out float result)
        {
            index = 0;
            result = ParseExpression();
            SkipWhitespace();
            return index >= text.Length;
        }

        private float ParseExpression()
        {
            float value = ParseTerm();
            while (true)
            {
                SkipWhitespace();
                if (Match('+'))
                {
                    value += ParseTerm();
                }
                else if (Match('-'))
                {
                    value -= ParseTerm();
                }
                else
                {
                    return value;
                }
            }
        }

        private float ParseTerm()
        {
            float value = ParseFactor();
            while (true)
            {
                SkipWhitespace();
                if (Match('*'))
                {
                    value *= ParseFactor();
                }
                else if (Match('/'))
                {
                    float divisor = ParseFactor();
                    value = Mathf.Approximately(divisor, 0f) ? 0f : value / divisor;
                }
                else
                {
                    return value;
                }
            }
        }

        private float ParseFactor()
        {
            SkipWhitespace();
            if (Match('+'))
            {
                return ParseFactor();
            }

            if (Match('-'))
            {
                return -ParseFactor();
            }

            if (Match('('))
            {
                float value = ParseExpression();
                Match(')');
                return value;
            }

            if (index < text.Length && (char.IsLetter(text[index]) || text[index] == '_'))
            {
                string identifier = ReadIdentifier();
                return resolveIdentifier != null ? resolveIdentifier(identifier) : 0f;
            }

            return ReadNumber();
        }

        private string ReadIdentifier()
        {
            int start = index;
            while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_'))
            {
                index++;
            }

            return text.Substring(start, index - start);
        }

        private float ReadNumber()
        {
            int start = index;
            while (index < text.Length && (char.IsDigit(text[index]) || text[index] == '.'))
            {
                index++;
            }

            if (start == index)
            {
                return 0f;
            }

            string numberText = text.Substring(start, index - start);
            return float.TryParse(numberText, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;
        }

        private bool Match(char expected)
        {
            SkipWhitespace();
            if (index < text.Length && text[index] == expected)
            {
                index++;
                return true;
            }

            return false;
        }

        private void SkipWhitespace()
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }
        }
    }
}
