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
    public string SkillId { get; private set; }
    public string SourceChessId { get; private set; }

    public BattleEndGoldReward(
        string label,
        BattleEndGoldTrigger trigger,
        int amount,
        string skillId = "",
        string sourceChessId = "")
    {
        Label = string.IsNullOrWhiteSpace(label) ? "战后金币奖励" : label;
        Trigger = trigger;
        Amount = amount;
        SkillId = skillId != null ? skillId.Trim() : string.Empty;
        SourceChessId = sourceChessId != null ? sourceChessId.Trim() : string.Empty;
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

    public static bool MatchesBattleResult(BattleEndGoldTrigger trigger, bool victory)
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
    private const int TargetLowestHealthAlly = 112;
    private const int TargetNearestAlly = 121;
    private const int TargetRandomAlly = 131;
    private const int TargetSharedRandomAlly = 132;
    private const int TargetCurrentAttackTarget = 201;
    private const int TargetAllEnemies = 202;
    private const int TargetDamagingEnemy = 203;
    private const int TargetFarthestEnemy = 204;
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
    private const int TriggerEveryNAttack = 14;
    private const int TriggerEveryNReceivedAttack = 15;

    private const int EffectModifyAttribute = 101;
    private const int EffectRecoverResource = 102;
    private const int EffectFireDamage = 201;
    private const int EffectBayonetDamage = 202;
    private const int EffectCustomMechanism = 300;
    private const int EffectFollowupProjectile = 304;
    private const int EffectStun = 306;
    private const int EffectBounceShot = 307;
    private const int EffectFixedCharge = 308;
    private const int EffectControlImmunity = 309;
    private const int EffectMultiTargetShot = 310;

    private const int MaxSkillChainDepth = 16;

    private enum FormulaContextMode
    {
        Source,
        Target
    }

    private enum AreaRelation
    {
        Enemy,
        Ally,
        All,
        Self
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

    [Header("Skill Debug (Editor / Development Build Only)")]
    [SerializeField] private bool enableSkillEffectLogs = true;
    [SerializeField] private string skillLogChessIdFilter = string.Empty;
    [SerializeField] private string skillLogSkillIdFilter = string.Empty;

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
    private readonly Dictionary<UnitLogic, Queue<BounceShotCharge>> pendingBounceShotsByUnit = new Dictionary<UnitLogic, Queue<BounceShotCharge>>();
    private readonly Dictionary<UnitLogic, Queue<MultiTargetShotCharge>> pendingMultiTargetShotsByUnit = new Dictionary<UnitLogic, Queue<MultiTargetShotCharge>>();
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
    private readonly HashSet<string> warnedInvalidStunConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidBounceShotConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidFixedChargeConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidControlImmunityConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidMultiTargetShotConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidReceivedAttackTriggerConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedInvalidAreaConfigs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedTraitTiersWithoutSkill = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> warnedDuplicateTraitSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private bool definitionsLoaded;
    private bool battleActive;
    private bool battleStartQueued;
    private bool battleEndGoldRewardsCollected;
    private int battleStartDelayFrames;
    private int resolvingDepth;
    private int nextStatModifierOrder;
    private float battleStartedAt;
    private SkillDebugTrace activeSkillDebugTrace;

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
        UnitLogic.NormalAttackHitResolved += NotifyNormalAttackHitResolved;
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
        UnitLogic.NormalAttackHitResolved -= NotifyNormalAttackHitResolved;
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
        pendingBounceShotsByUnit.Clear();
        pendingMultiTargetShotsByUnit.Clear();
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
        warnedInvalidStunConfigs.Clear();
        warnedInvalidBounceShotConfigs.Clear();
        warnedInvalidFixedChargeConfigs.Clear();
        warnedInvalidControlImmunityConfigs.Clear();
        warnedInvalidMultiTargetShotConfigs.Clear();
        warnedInvalidAreaConfigs.Clear();
        warnedTraitTiersWithoutSkill.Clear();
        warnedDuplicateTraitSkillIds.Clear();
        EnsureDefinitionsLoaded();
        battleActive = true;
        battleStartedAt = Time.time;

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
        pendingBounceShotsByUnit.Clear();
        pendingMultiTargetShotsByUnit.Clear();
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
        BattleRewardEntry[] resolved = BattleEndGoldRewardResolver.Resolve(victory, battleEndGoldRewards);
        EmitBattleEndGoldSkillDebugLogs(victory);
        return resolved;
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

                string chessId = unit.unitDataConfig != null ? unit.unitDataConfig.chessId : string.Empty;
                TryAddBattleEndGoldReward(skill, unit.GetDisplayName(), chessId);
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

    private void TryAddBattleEndGoldReward(SkillDefinition skill, string sourceLabel, string sourceChessId = "")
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
        battleEndGoldRewards.Add(new BattleEndGoldReward(label, trigger, amount, skill.SkillID, sourceChessId));
    }

    private void EmitBattleEndGoldSkillDebugLogs(bool victory)
    {
        if (!CanCollectSkillDebugLogs())
        {
            return;
        }

        string skillFilter = skillLogSkillIdFilter != null ? skillLogSkillIdFilter.Trim() : string.Empty;
        string chessFilter = skillLogChessIdFilter != null ? skillLogChessIdFilter.Trim() : string.Empty;
        for (int i = 0; i < battleEndGoldRewards.Count; i++)
        {
            BattleEndGoldReward reward = battleEndGoldRewards[i];
            if (reward == null
                || reward.Amount <= 0
                || !BattleEndGoldRewardResolver.MatchesBattleResult(reward.Trigger, victory)
                || (!string.IsNullOrWhiteSpace(skillFilter)
                    && !string.Equals(reward.SkillId, skillFilter, StringComparison.OrdinalIgnoreCase))
                || (!string.IsNullOrWhiteSpace(chessFilter)
                    && !string.Equals(reward.SourceChessId, chessFilter, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            Debug.Log(
                "[技能生效][战斗 "
                + Mathf.Max(0f, Time.time - battleStartedAt).ToString("0.00", CultureInfo.InvariantCulture)
                + " 秒] [玩家]战后奖励｜"
                + (string.IsNullOrWhiteSpace(reward.SkillId) ? "无 SkillID" : reward.SkillId)
                + "｜"
                + GetSkillDebugTriggerLabel((int)reward.Trigger)
                + "\n- 成功："
                + reward.Label
                + "，金币 +"
                + reward.Amount.ToString(CultureInfo.InvariantCulture),
                this);
        }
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
        InvokeTraitEventTrigger(TriggerDamaged, damagedUnit, attacker);
    }

    private void NotifyNormalAttackHitResolved(UnitLogic damagedUnit, UnitLogic attacker, int actualDamage, AttackDamageTrack damageTrack)
    {
        if (!battleActive || damagedUnit == null || !damagedUnit.IsAlive)
        {
            return;
        }

        InvokeUnitReceivedAttackTriggers(damagedUnit, attacker, actualDamage);
        InvokeTraitReceivedAttackTriggers(damagedUnit, attacker, actualDamage);
    }

    private void InvokeUnitReceivedAttackTriggers(UnitLogic source, UnitLogic attacker, int actualDamage)
    {
        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null || runtime.Branches.Count == 0)
        {
            return;
        }

        for (int i = 0; i < runtime.Branches.Count; i++)
        {
            if (source == null || !source.IsAlive)
            {
                return;
            }

            SkillTriggerBranch branch = runtime.Branches[i];
            if (branch.TriggerKind == TriggerDamaged)
            {
                if (actualDamage > 0 && CanInvokeUnitSkillTrigger(source, TriggerDamaged))
                {
                    StartUnitSkillBranch(runtime, branch, source, attacker, -1f, 0);
                    StartUnitSkillBranch(runtime, branch, source, attacker, -1f, 1);
                }
            }
            else if (branch.TriggerKind == TriggerEveryNReceivedAttack
                && CanInvokeUnitSkillTrigger(source, TriggerEveryNReceivedAttack))
            {
                AdvanceReceivedAttackTrigger(runtime, branch, source, attacker);
            }
        }
    }

    private void InvokeTraitReceivedAttackTriggers(UnitLogic eventSource, UnitLogic attacker, int actualDamage)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || !runtime.IsQualifyingUnit(eventSource))
            {
                continue;
            }

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind == TriggerDamaged)
                {
                    if (actualDamage > 0)
                    {
                        StartTraitEventBranch(runtime, branch, eventSource, attacker);
                    }
                }
                else if (branch.TriggerKind == TriggerEveryNReceivedAttack)
                {
                    AdvanceTraitReceivedAttackTrigger(runtime, branch, eventSource, attacker);
                }
            }
        }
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
        InvokeCountedTrigger(source, TriggerEveryNAttack, attackTarget);
        InvokeTraitCountedTrigger(source, TriggerEveryNAttack, attackTarget);
    }

    private void NotifyBayonetAttack(UnitLogic source, UnitLogic attackTarget)
    {
        if (!battleActive || source == null)
        {
            return;
        }

        InvokeCountedTrigger(source, TriggerEveryNBayonet, attackTarget);
        InvokeTraitCountedTrigger(source, TriggerEveryNBayonet, attackTarget);
        InvokeCountedTrigger(source, TriggerEveryNAttack, attackTarget);
        InvokeTraitCountedTrigger(source, TriggerEveryNAttack, attackTarget);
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

        if (ReadTriggerKind(definition) == TriggerEveryNReceivedAttack
            && !TryReadReceivedAttackInterval(definition, out _))
        {
            WarnInvalidReceivedAttackTriggerConfigOnce(definition, "requires exactly {15,N}, where N is a positive integer. This effect cell is disabled.");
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

        runtime = new UnitSkillRuntime(unit, GetSkillDefinitionCellsForUnit(unit));
        runtimeByUnit[unit] = runtime;
        return runtime;
    }

    private List<SkillConfigurationCell> GetSkillDefinitionCellsForUnit(UnitLogic unit)
    {
        List<SkillConfigurationCell> cells = new List<SkillConfigurationCell>();
        if (unit == null || unit.unitDataConfig == null)
        {
            return cells;
        }

        UnitLogicDataSO unitData = unit.unitDataConfig;
        AddUnitSkillConfigurationCell(cells, unit, "SkillIds", SplitTopLevel(unitData.skillIds));
        AddUnitSkillConfigurationCell(cells, unit, "BayonetId", SplitTopLevel(unitData.bayonetId));
        return cells;
    }

    private void AddUnitSkillConfigurationCell(List<SkillConfigurationCell> cells, UnitLogic unit, string cellName, IReadOnlyList<string> skillIds)
    {
        if (cells == null || skillIds == null || skillIds.Count == 0)
        {
            return;
        }

        List<SkillDefinition> definitions = new List<SkillDefinition>();
        HashSet<string> seenSkillIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < skillIds.Count; i++)
        {
            string skillId = skillIds[i] != null ? skillIds[i].Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(skillId) || !seenSkillIds.Add(skillId))
            {
                continue;
            }

            if (skillDefinitionsById.TryGetValue(skillId, out List<SkillDefinition> rows))
            {
                for (int definitionIndex = 0; definitionIndex < rows.Count; definitionIndex++)
                {
                    AddUniqueDefinition(definitions, rows[definitionIndex]);
                }
            }
            else
            {
                WarnMissingSkillIdOnce(skillId, unit);
            }
        }

        if (definitions.Count > 0)
        {
            string ownerKey = unit != null ? unit.GetInstanceID().ToString(CultureInfo.InvariantCulture) : "0";
            cells.Add(new SkillConfigurationCell(ownerKey + ":" + cellName, definitions));
        }
    }

    private List<SkillDefinition> GetSkillDefinitionsForUnit(UnitLogic unit)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        List<SkillConfigurationCell> cells = GetSkillDefinitionCellsForUnit(unit);
        for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
        {
            SkillConfigurationCell cell = cells[cellIndex];
            for (int definitionIndex = 0; definitionIndex < cell.Definitions.Count; definitionIndex++)
            {
                AddUniqueDefinition(result, cell.Definitions[definitionIndex]);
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
        if (!CanInvokeUnitSkillTrigger(source, triggerType))
        {
            string reason = source != null && source.IsStunned
                ? "释放者处于眩晕状态，本次触发被阻止"
                : "释放者正在定点冲锋，本次触发被阻止";
            EmitBlockedUnitSkillBranches(source, triggerType, eventTarget, reason);
            return;
        }

        if (resolutionPhase < 0)
        {
            InvokeUnitTrigger(source, triggerType, eventTarget, firepowerAtCriticalHit, 0);
            InvokeUnitTrigger(source, triggerType, eventTarget, firepowerAtCriticalHit, 1);
            return;
        }

        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null || runtime.Branches.Count == 0)
        {
            return;
        }

        for (int i = 0; i < runtime.Branches.Count; i++)
        {
            SkillTriggerBranch branch = runtime.Branches[i];
            if (branch.TriggerKind == triggerType && BranchHasResolutionPhaseEffect(branch, resolutionPhase))
            {
                StartUnitSkillBranch(runtime, branch, source, eventTarget, firepowerAtCriticalHit, resolutionPhase);
            }
        }
    }

    private static bool CanInvokeUnitSkillTrigger(UnitLogic source, int triggerType)
    {
        if (source == null)
        {
            return true;
        }

        if (source.IsStunned)
        {
            return triggerType == TriggerPassive
                || triggerType == TriggerBattleStart
                || triggerType == TriggerDeath
                || triggerType == TriggerEveryNReceivedAttack;
        }

        if (source.IsFixedCharging)
        {
            return triggerType == TriggerPassive
                || triggerType == TriggerBattleStart
                || triggerType == TriggerDeath
                || triggerType == TriggerDamaged
                || triggerType == TriggerCriticalAttack
                || triggerType == TriggerKill
                || triggerType == TriggerEveryNReceivedAttack;
        }

        return true;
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

    private bool BranchHasResolutionPhaseEffect(SkillTriggerBranch branch, int resolutionPhase)
    {
        if (branch == null)
        {
            return false;
        }

        for (int i = 0; i < branch.Effects.Count; i++)
        {
            if (MatchesResolutionPhase(branch.Effects[i], resolutionPhase))
            {
                return true;
            }
        }

        return false;
    }

    private void InvokeCountedTrigger(UnitLogic source, int triggerType, UnitLogic eventTarget)
    {
        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null || runtime.Branches.Count == 0)
        {
            return;
        }

        for (int i = 0; i < runtime.Branches.Count; i++)
        {
            SkillTriggerBranch branch = runtime.Branches[i];
            if (branch.TriggerKind != triggerType)
            {
                continue;
            }

            SkillBranchState state = runtime.GetBranchState(branch);
            if (state.IsResolving)
            {
                EmitBlockedSkillBranch(branch, state, source, eventTarget, null, "同一技能触发链仍在执行，本次触发被忽略");
                continue;
            }

            int interval = Mathf.Max(1, Mathf.RoundToInt(ReadTriggerNumber(branch.Effects[0], 1f)));
            state.Count++;
            if (state.Count >= interval)
            {
                state.Count = 0;
                StartUnitSkillBranch(runtime, branch, source, eventTarget);
            }
        }
    }

    private void AdvanceReceivedAttackTrigger(UnitSkillRuntime runtime, SkillTriggerBranch branch, UnitLogic source, UnitLogic attacker)
    {
        if (runtime == null || branch == null || source == null || !source.IsAlive)
        {
            return;
        }

        SkillBranchState state = runtime.GetBranchState(branch);
        if (state.IsResolving)
        {
            EmitBlockedSkillBranch(branch, state, source, attacker, null, "同一技能触发链仍在执行，本次触发被忽略");
            return;
        }

        if (!TryReadReceivedAttackInterval(branch.Effects[0], out int interval))
        {
            return;
        }

        state.Count++;
        if (state.Count >= interval)
        {
            state.Count = 0;
            StartUnitSkillBranch(runtime, branch, source, attacker);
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
            if (!IsUsableSkillSource(source) || runtime == null || runtime.Branches.Count == 0)
            {
                continue;
            }

            if (source.IsStunned)
            {
                continue;
            }

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind != TriggerPeriodic)
                {
                    continue;
                }

                SkillBranchState state = runtime.GetBranchState(branch);
                if (state.IsResolving)
                {
                    continue;
                }

                float interval = Mathf.Max(0.1f, ReadTriggerNumber(branch.Effects[0], 1f));
                state.ElapsedSeconds += Mathf.Max(0f, deltaTime);
                if (state.ElapsedSeconds < interval)
                {
                    continue;
                }

                state.ElapsedSeconds = 0f;
                StartUnitSkillBranch(runtime, branch, source, null);
            }
        }

        TickPeriodicTraitSkills(deltaTime);
    }

    private void StartUnitSkillBranch(
        UnitSkillRuntime runtime,
        SkillTriggerBranch branch,
        UnitLogic source,
        UnitLogic eventTarget,
        float firepowerAtCriticalHit = -1f,
        int resolutionPhase = -1)
    {
        if (runtime == null || branch == null || source == null)
        {
            return;
        }

        SkillBranchState state = runtime.GetBranchState(branch);
        if (state.IsResolving)
        {
            EmitBlockedSkillBranch(branch, state, source, eventTarget, null, "同一技能触发链仍在执行，本次触发被忽略");
            return;
        }

        PrepareSharedRandomTargetsForBranch(branch, state, resolutionPhase);
        StartSkillChain(branch, state, source, eventTarget, firepowerAtCriticalHit, resolutionPhase);
    }

    private void PrepareSharedRandomTargetsForBranch(SkillTriggerBranch branch, SkillBranchState state, int resolutionPhase)
    {
        if (state == null)
        {
            return;
        }

        if (resolutionPhase != 1 || !BranchHasResolutionPhaseEffect(branch, 0))
        {
            state.ClearSharedRandomTargets();
        }
    }

    private void StartSkillChain(
        SkillTriggerBranch branch,
        SkillBranchState state,
        UnitLogic source,
        UnitLogic eventTarget,
        float firepowerAtCriticalHit = -1f,
        int resolutionPhase = -1,
        TraitSkillRuntime traitRuntime = null)
    {
        if (branch == null
            || state == null
            || state.IsResolving
            || source == null
            || (!source.IsAlive && branch.TriggerKind != TriggerDeath)
            || resolvingDepth >= MaxSkillChainDepth)
        {
            return;
        }

        List<SkillDefinition> executionEffects = BuildExecutionEffects(branch, resolutionPhase);
        if (executionEffects.Count == 0)
        {
            return;
        }

        SkillDebugTrace debugTrace = BeginSkillDebugTrace(branch, state, source, eventTarget, resolutionPhase, traitRuntime);
        state.IsResolving = true;
        ContinueSkillChain(new SkillChainExecution(
            branch,
            executionEffects,
            state,
            source,
            eventTarget,
            firepowerAtCriticalHit,
            resolutionPhase,
            traitRuntime,
            debugTrace));
    }

    private List<SkillDefinition> BuildExecutionEffects(SkillTriggerBranch branch, int resolutionPhase)
    {
        List<SkillDefinition> result = new List<SkillDefinition>();
        if (branch == null)
        {
            return result;
        }

        if (resolutionPhase >= 0)
        {
            for (int i = 0; i < branch.Effects.Count; i++)
            {
                if (MatchesResolutionPhase(branch.Effects[i], resolutionPhase))
                {
                    result.Add(branch.Effects[i]);
                }
            }

            return result;
        }

        for (int phase = 0; phase <= 1; phase++)
        {
            for (int i = 0; i < branch.Effects.Count; i++)
            {
                if (MatchesResolutionPhase(branch.Effects[i], phase))
                {
                    result.Add(branch.Effects[i]);
                }
            }
        }

        return result;
    }

    private void ContinueSkillChain(SkillChainExecution execution)
    {
        if (execution == null || execution.Branch == null || execution.State == null)
        {
            return;
        }

        if (!battleActive
            || execution.Source == null
            || (!execution.Source.IsAlive && execution.Branch.TriggerKind != TriggerDeath))
        {
            CompleteSkillChain(execution);
            return;
        }

        while (execution.NextEffectIndex < execution.Effects.Count)
        {
            SkillDefinition skill = execution.Effects[execution.NextEffectIndex++];
            if (skill == null)
            {
                continue;
            }

            if (skill.EffectType == EffectFixedCharge)
            {
                if (!TryStartFixedChargeStep(execution, skill))
                {
                    CompleteSkillChain(execution);
                }

                return;
            }

            if (execution.TraitRuntime != null && IsSummonSkill(skill))
            {
                InvokeTraitSummonWithDebug(execution, skill);
            }
            else
            {
                InvokeSkillWithDebug(
                    skill,
                    execution.Source,
                    execution.EventTarget,
                    execution.FirepowerAtCriticalHit,
                    execution.State.GetSharedRandomTarget(execution.Source),
                    execution.DebugTrace);
            }
        }

        CompleteSkillChain(execution);
    }

    private bool TryStartFixedChargeStep(SkillChainExecution execution, SkillDefinition skill)
    {
        if (execution == null || skill == null || execution.Source == null)
        {
            return false;
        }

        ResolveTargets(
            skill.TargetType,
            execution.Source,
            execution.EventTarget,
            scratchTargets,
            execution.State.GetSharedRandomTarget(execution.Source));
        if (scratchTargets.Count != 1 || scratchTargets[0] == null || !scratchTargets[0].IsAlive)
        {
            if (scratchTargets.Count > 1)
            {
                WarnInvalidFixedChargeConfigOnce(skill, "requires a TargetType that resolves exactly one position anchor.");
            }

            AddSkillDebugFailure(execution.DebugTrace, skill, "没有可用的唯一冲锋位置锚点");
            return false;
        }

        string speedFormula = SingleFormulaParam(skill.EffectParams);
        if (!TryEvaluateFormulaStrict(speedFormula, execution.Source, out float speed) || speed <= 0f)
        {
            WarnInvalidFixedChargeConfigOnce(skill, "requires a speed formula that evaluates to a positive number of grid cells per second.");
            AddSkillDebugFailure(execution.DebugTrace, skill, "冲锋速度公式无效或结果不大于 0");
            return false;
        }

        UnitLogic chargeTarget = scratchTargets[0];
        Vector3 destination = scratchTargets[0].transform.position;
        bool started = execution.Source.TryBeginFixedCharge(destination, speed, reachedDestination =>
        {
            if (reachedDestination && battleActive && execution.Source != null && execution.Source.IsAlive)
            {
                AddSkillDebugSuccess(execution.DebugTrace, skill, "冲锋抵达 " + FormatSkillDebugUnit(chargeTarget));
                ContinueSkillChain(execution);
            }
            else
            {
                string reason = !battleActive
                    ? "战斗已结束，冲锋链被取消"
                    : "释放者途中死亡或冲锋未能抵达";
                AddSkillDebugFailure(execution.DebugTrace, skill, reason);
                CompleteSkillChain(execution);
            }
        });

        if (!started)
        {
            WarnInvalidFixedChargeConfigOnce(skill, "could not start because the source is unavailable or is already performing another fixed charge.");
            AddSkillDebugFailure(execution.DebugTrace, skill, "释放者不可用或正在执行另一段定点冲锋");
        }

        return started;
    }

    private void CompleteSkillChain(SkillChainExecution execution)
    {
        if (execution != null && execution.State != null)
        {
            execution.State.IsResolving = false;
            CompleteSkillDebugTrace(execution);
        }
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
            if (runtime == null || runtime.Branches.Count == 0)
            {
                continue;
            }

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind == triggerType && BranchHasResolutionPhaseEffect(branch, resolutionPhase))
                {
                    StartTraitContextBranch(runtime, branch, eventTarget, resolutionPhase);
                }
            }
        }
    }

    private void TickPeriodicTraitSkills(float deltaTime)
    {
        for (int runtimeIndex = 0; runtimeIndex < traitSkillRuntimes.Count; runtimeIndex++)
        {
            TraitSkillRuntime runtime = traitSkillRuntimes[runtimeIndex];
            if (runtime == null || runtime.Branches.Count == 0)
            {
                continue;
            }

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind != TriggerPeriodic)
                {
                    continue;
                }

                SkillBranchState state = runtime.GetBranchState(branch, null);
                if (state.IsResolving)
                {
                    continue;
                }

                float interval = Mathf.Max(0.1f, ReadTriggerNumber(branch.Effects[0], 1f));
                state.ElapsedSeconds += Mathf.Max(0f, deltaTime);
                if (state.ElapsedSeconds < interval)
                {
                    continue;
                }

                state.ElapsedSeconds = 0f;
                StartTraitContextBranch(runtime, branch, null);
            }
        }
    }

    private void StartTraitContextBranch(
        TraitSkillRuntime runtime,
        SkillTriggerBranch branch,
        UnitLogic eventTarget,
        int resolutionPhase = -1)
    {
        if (runtime == null || branch == null)
        {
            return;
        }

        SkillBranchState state = runtime.GetBranchState(branch, null);
        if (state.IsResolving)
        {
            EmitBlockedSkillBranch(branch, state, null, eventTarget, runtime, "同一羁绊技能触发链仍在执行，本次触发被忽略");
            return;
        }

        PrepareSharedRandomTargetsForBranch(branch, state, resolutionPhase);
        SkillDebugTrace debugTrace = BeginSkillDebugTrace(branch, state, null, eventTarget, resolutionPhase, runtime);
        state.IsResolving = true;
        try
        {
            List<SkillDefinition> executionEffects = BuildExecutionEffects(branch, resolutionPhase);
            for (int i = 0; i < executionEffects.Count; i++)
            {
                SkillDefinition skill = executionEffects[i];
                if (skill == null)
                {
                    continue;
                }

                if (skill.EffectType == EffectFixedCharge)
                {
                    WarnInvalidFixedChargeConfigOnce(skill, "cannot run from a trait trigger that has no unique event source.");
                    AddSkillDebugFailure(debugTrace, skill, "羁绊触发没有唯一事件来源，不能执行定点冲锋");
                    break;
                }

                InvokeTraitSkill(runtime, skill, eventTarget, state, debugTrace);
            }
        }
        finally
        {
            state.IsResolving = false;
            CompleteSkillDebugTrace(branch, state, resolutionPhase, debugTrace);
        }
    }

    private void StartTraitEventBranch(
        TraitSkillRuntime runtime,
        SkillTriggerBranch branch,
        UnitLogic eventSource,
        UnitLogic eventTarget,
        float firepowerAtCriticalHit = -1f)
    {
        if (runtime == null || branch == null || eventSource == null)
        {
            return;
        }

        SkillBranchState state = runtime.GetBranchState(branch, eventSource);
        if (state.IsResolving)
        {
            EmitBlockedSkillBranch(branch, state, eventSource, eventTarget, runtime, "同一羁绊技能触发链仍在执行，本次触发被忽略");
            return;
        }

        PrepareSharedRandomTargetsForBranch(branch, state, -1);
        StartSkillChain(branch, state, eventSource, eventTarget, firepowerAtCriticalHit, -1, runtime);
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

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind != triggerType)
                {
                    continue;
                }

                StartTraitEventBranch(runtime, branch, eventSource, eventTarget);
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

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind == triggerType)
                {
                    StartTraitEventBranch(runtime, branch, eventSource, eventTarget, firepowerAtCriticalHit);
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

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch == null || branch.TriggerKind != TriggerKill)
                {
                    continue;
                }

                StartTraitEventBranch(runtime, branch, killer, killedUnit);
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

            for (int i = 0; i < runtime.Branches.Count; i++)
            {
                SkillTriggerBranch branch = runtime.Branches[i];
                if (branch.TriggerKind != triggerType)
                {
                    continue;
                }

                SkillBranchState state = runtime.GetBranchState(branch, eventSource);
                if (state.IsResolving)
                {
                    EmitBlockedSkillBranch(branch, state, eventSource, eventTarget, runtime, "同一羁绊技能触发链仍在执行，本次触发被忽略");
                    continue;
                }

                int interval = Mathf.Max(1, Mathf.RoundToInt(ReadTriggerNumber(branch.Effects[0], 1f)));
                state.Count++;
                if (state.Count >= interval)
                {
                    state.Count = 0;
                    StartTraitEventBranch(runtime, branch, eventSource, eventTarget);
                }
            }
        }
    }

    private void AdvanceTraitReceivedAttackTrigger(TraitSkillRuntime runtime, SkillTriggerBranch branch, UnitLogic eventSource, UnitLogic attacker)
    {
        if (runtime == null || branch == null || eventSource == null || !eventSource.IsAlive)
        {
            return;
        }

        SkillBranchState state = runtime.GetBranchState(branch, eventSource);
        if (state.IsResolving)
        {
            EmitBlockedSkillBranch(branch, state, eventSource, attacker, runtime, "同一羁绊技能触发链仍在执行，本次触发被忽略");
            return;
        }

        if (!TryReadReceivedAttackInterval(branch.Effects[0], out int interval))
        {
            return;
        }

        state.Count++;
        if (state.Count >= interval)
        {
            state.Count = 0;
            StartTraitEventBranch(runtime, branch, eventSource, attacker);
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

    private void InvokeTraitSkill(
        TraitSkillRuntime runtime,
        SkillDefinition skill,
        UnitLogic eventTarget,
        SkillBranchState sharedTargetState = null,
        SkillDebugTrace debugTrace = null)
    {
        if (runtime == null || skill == null || resolvingDepth >= MaxSkillChainDepth)
        {
            AddSkillDebugFailure(debugTrace, skill, "羁绊技能无法进入结算或连锁深度达到上限");
            return;
        }

        if (IsSummonSkill(skill))
        {
            UnitLogic summonSource = FindTraitContextSource(runtime);
            if (summonSource != null)
            {
                SkillDebugTrace previousSummonDebugTrace = activeSkillDebugTrace;
                try
                {
                    activeSkillDebugTrace = debugTrace;
                    SkillDebugEffectSnapshot before = debugTrace != null ? CaptureSkillDebugEffectSnapshot(debugTrace) : null;
                    ApplyTraitSummon(runtime, skill, summonSource, eventTarget);
                    RecordSkillDebugEffect(debugTrace, skill, summonSource, new List<UnitLogic> { summonSource }, eventTarget, before);
                }
                finally
                {
                    activeSkillDebugTrace = previousSummonDebugTrace;
                }
            }
            else
            {
                AddSkillDebugFailure(debugTrace, skill, "羁绊没有可用的事件来源单位");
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
                    InvokeSkillWithDebug(
                        skill,
                        source,
                        eventTarget,
                        -1f,
                        sharedTargetState != null ? sharedTargetState.GetSharedRandomTarget(source) : null,
                        debugTrace);
                }
            }

            return;
        }

        UnitLogic contextSource = FindTraitContextSource(runtime);
        if (contextSource == null)
        {
            AddSkillDebugFailure(debugTrace, skill, "羁绊没有可用的上下文来源单位");
            return;
        }

        resolvingDepth++;
        SkillDebugTrace previousDebugTrace = activeSkillDebugTrace;
        try
        {
            activeSkillDebugTrace = debugTrace;
            ResolveTraitTargets(skill.TargetType, runtime, contextSource, eventTarget, scratchTargets);
            if (scratchTargets.Count == 0 && ShouldFallbackToSourceForCustomMechanism(skill))
            {
                scratchTargets.Add(contextSource);
            }

            List<UnitLogic> targets = new List<UnitLogic>(scratchTargets);
            SkillDebugEffectSnapshot before = debugTrace != null ? CaptureSkillDebugEffectSnapshot(debugTrace) : null;
            ApplyEffect(skill, contextSource, targets, eventTarget, FormulaContextMode.Target);
            RecordSkillDebugEffect(debugTrace, skill, contextSource, targets, eventTarget, before);
        }
        finally
        {
            activeSkillDebugTrace = previousDebugTrace;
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
            case TargetSharedRandomAlly:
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

    private void InvokeSkill(
        SkillDefinition skill,
        UnitLogic source,
        UnitLogic eventTarget,
        float firepowerAtCriticalHit = -1f,
        SharedRandomTargetState sharedTargetState = null)
    {
        InvokeSkillWithDebug(skill, source, eventTarget, firepowerAtCriticalHit, sharedTargetState, null);
    }

    private void InvokeSkillWithDebug(
        SkillDefinition skill,
        UnitLogic source,
        UnitLogic eventTarget,
        float firepowerAtCriticalHit = -1f,
        SharedRandomTargetState sharedTargetState = null,
        SkillDebugTrace debugTrace = null)
    {
        if (skill == null || source == null || resolvingDepth >= MaxSkillChainDepth)
        {
            AddSkillDebugFailure(debugTrace, skill, source == null ? "没有可用的技能释放者" : "技能连锁深度达到上限");
            return;
        }

        resolvingDepth++;
        SkillDebugTrace previousDebugTrace = activeSkillDebugTrace;
        try
        {
            activeSkillDebugTrace = debugTrace;
            ResolveTargets(skill.TargetType, source, eventTarget, scratchTargets, sharedTargetState);
            if (scratchTargets.Count == 0 && ShouldFallbackToSourceForCustomMechanism(skill))
            {
                scratchTargets.Add(source);
            }

            List<UnitLogic> targets = new List<UnitLogic>(scratchTargets);
            SkillDebugEffectSnapshot before = debugTrace != null ? CaptureSkillDebugEffectSnapshot(debugTrace) : null;
            ApplyEffect(skill, source, targets, eventTarget, FormulaContextMode.Source, firepowerAtCriticalHit);
            RecordSkillDebugEffect(debugTrace, skill, source, targets, eventTarget, before);
        }
        finally
        {
            activeSkillDebugTrace = previousDebugTrace;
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

        RemoveDeadEffectTargetsUnlessRevive(skill, targets);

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
            case EffectStun:
                ApplyStun(skill, source, targets, formulaContextMode);
                break;
            case EffectBounceShot:
                ApplyBounceShot(skill, targets);
                break;
            case EffectFixedCharge:
                ApplyStandaloneFixedCharge(skill, source, targets);
                break;
            case EffectControlImmunity:
                ApplyControlImmunity(skill, source, targets, formulaContextMode);
                break;
            case EffectMultiTargetShot:
                ApplyMultiTargetShot(skill, targets);
                break;
            default:
                WarnUnsupportedEffectOnce(skill, "unsupported EffectType=" + skill.EffectType + ".");
                break;
        }
    }

    private void RemoveDeadEffectTargetsUnlessRevive(SkillDefinition skill, List<UnitLogic> targets)
    {
        if (targets == null || IsReviveMechanism(skill))
        {
            return;
        }

        targets.RemoveAll(target => target == null || !target.IsAlive);
    }

    private bool IsReviveMechanism(SkillDefinition skill)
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

        string mechanism = NormalizeKey(parts[0]);
        return mechanism == "revive" || mechanism == "reviveunit" || mechanism == "303";
    }

    private void ApplyStandaloneFixedCharge(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets)
    {
        if (source == null || targets == null || targets.Count != 1 || targets[0] == null || !targets[0].IsAlive)
        {
            return;
        }

        string speedFormula = SingleFormulaParam(skill != null ? skill.EffectParams : string.Empty);
        if (!TryEvaluateFormulaStrict(speedFormula, source, out float speed) || speed <= 0f)
        {
            WarnInvalidFixedChargeConfigOnce(skill, "requires a speed formula that evaluates to a positive number of grid cells per second.");
            return;
        }

        if (!source.TryBeginFixedCharge(targets[0].transform.position, speed, null))
        {
            WarnInvalidFixedChargeConfigOnce(skill, "could not start because the source is unavailable or is already performing another fixed charge.");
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

    private void WarnInvalidStunConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed Stun>";
        if (warnedInvalidStunConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] Stun skill " + skillId + " " + message);
        }
    }

    private void WarnInvalidBounceShotConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed BounceShot>";
        if (warnedInvalidBounceShotConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] BounceShot skill " + skillId + " " + message);
        }
    }

    private void WarnInvalidMultiTargetShotConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed MultiTargetShot>";
        if (warnedInvalidMultiTargetShotConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] MultiTargetShot skill " + skillId + " " + message);
        }
    }

    private void WarnInvalidFixedChargeConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed FixedCharge>";
        if (warnedInvalidFixedChargeConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] FixedCharge skill " + skillId + " " + message);
        }
    }

    private void WarnInvalidControlImmunityConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed ControlImmunity>";
        if (warnedInvalidControlImmunityConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] ControlImmunity skill " + skillId + " " + message);
        }
    }

    private void WarnInvalidAreaConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID) ? skill.SkillID.Trim() : "<unnamed AreaEffect>";
        if (warnedInvalidAreaConfigs.Add(skillId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] Area effect skill " + skillId + " " + message);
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
            AddSkillDebugFailure(activeSkillDebugTrace, skill, "死亡时不在战场格内，本次召唤被丢弃");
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
                AddSkillDebugSuccess(
                    activeSkillDebugTrace,
                    skill,
                    "召唤触发进度 " + attempt.TriggerProgress + "/" + attempt.TriggersRequired);
                LogSummon(source.faction, sourceLabel, "触发池 " + attempt.TriggerProgress + "/" + attempt.TriggersRequired + "。");
                return;
            case SummonTriggerAttemptKind.CapReached:
                AddSkillDebugFailure(
                    activeSkillDebugTrace,
                    skill,
                    chessId + " 已达到场上数量上限 " + maxActiveCount + "，本次召唤被丢弃");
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
            AddSkillDebugFailure(activeSkillDebugTrace, skill, "没有可用召唤格，本次召唤被丢弃");
            LogSummon(source.faction, sourceLabel, "触发池达到 " + triggersRequired + "/" + triggersRequired + "，但没有可用召唤格，本次丢弃。");
            return;
        }

        int activeAfterSpawn = CountActiveSummons(source.faction, chessId);
        string partialSuffix = spawnedCount < spawnCount ? "，其余名额已丢弃" : string.Empty;
        AddSkillDebugSuccess(
            activeSkillDebugTrace,
            skill,
            "生成 " + spawnedCount + " 个 " + chessId + "（在场 " + activeAfterSpawn + "/" + maxActiveCount + "）" + partialSuffix);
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

    private void ApplyStun(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        if (!TryParseDirectOrAreaEffect(skill, out string durationFormula, out string radiusFormula, out AreaRelation relation, out bool isArea))
        {
            return;
        }

        float sourceDuration = formulaContextMode == FormulaContextMode.Source
            ? EvaluateFormula(durationFormula, source, 0f)
            : 0f;

        if (!isArea)
        {
            ApplyStunToRecipients(skill, source, targets, formulaContextMode, durationFormula, sourceDuration);
            return;
        }

        for (int centerIndex = 0; centerIndex < targets.Count; centerIndex++)
        {
            UnitLogic center = targets[centerIndex];
            if (center == null || !center.IsAlive)
            {
                continue;
            }

            UnitLogic radiusFormulaUnit = GetFormulaContextUnit(formulaContextMode, source, center);
            if (!TryEvaluateFormulaStrict(radiusFormula, radiusFormulaUnit, out float radius) || radius < 0f)
            {
                WarnInvalidAreaConfigOnce(skill, "requires a radius formula that evaluates to zero or a positive number of grid cells.");
                continue;
            }

            List<UnitLogic> recipients = new List<UnitLogic>();
            CollectAreaRecipients(source, center, radius, relation, recipients);
            ApplyStunToRecipients(skill, source, recipients, formulaContextMode, durationFormula, sourceDuration);
        }
    }

    private void ApplyStunToRecipients(
        SkillDefinition skill,
        UnitLogic source,
        List<UnitLogic> recipients,
        FormulaContextMode formulaContextMode,
        string durationFormula,
        float sourceDuration)
    {
        if (recipients == null)
        {
            return;
        }

        for (int i = 0; i < recipients.Count; i++)
        {
            UnitLogic target = recipients[i];
            if (target == null || !target.IsAlive)
            {
                continue;
            }

            UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
            float duration = formulaContextMode == FormulaContextMode.Target
                ? EvaluateFormula(durationFormula, formulaUnit, 0f)
                : sourceDuration;
            if (duration <= 0f)
            {
                WarnInvalidStunConfigOnce(skill, "requires a duration formula that evaluates to a positive number of seconds.");
                continue;
            }

            target.ApplyStun(duration);
        }
    }

    private void ApplyControlImmunity(SkillDefinition skill, UnitLogic source, List<UnitLogic> targets, FormulaContextMode formulaContextMode)
    {
        if (!TryParseDirectOrAreaEffect(
                skill,
                AreaRelation.Ally,
                out string durationFormula,
                out string radiusFormula,
                out AreaRelation relation,
                out bool isArea))
        {
            return;
        }

        float sourceDuration = 0f;
        if (formulaContextMode == FormulaContextMode.Source
            && !TryEvaluateControlImmunityDuration(skill, durationFormula, source, out sourceDuration))
        {
            return;
        }

        if (!isArea)
        {
            ApplyControlImmunityToRecipients(skill, source, targets, formulaContextMode, durationFormula, sourceDuration);
            return;
        }

        for (int centerIndex = 0; centerIndex < targets.Count; centerIndex++)
        {
            UnitLogic center = targets[centerIndex];
            if (center == null || !center.IsAlive)
            {
                continue;
            }

            UnitLogic radiusFormulaUnit = GetFormulaContextUnit(formulaContextMode, source, center);
            if (!TryEvaluateFormulaStrict(radiusFormula, radiusFormulaUnit, out float radius) || radius < 0f)
            {
                WarnInvalidAreaConfigOnce(skill, "requires a radius formula that evaluates to zero or a positive number of grid cells.");
                continue;
            }

            List<UnitLogic> recipients = new List<UnitLogic>();
            CollectAreaRecipients(source, center, radius, relation, recipients);
            ApplyControlImmunityToRecipients(skill, source, recipients, formulaContextMode, durationFormula, sourceDuration);
        }
    }

    private void ApplyControlImmunityToRecipients(
        SkillDefinition skill,
        UnitLogic source,
        List<UnitLogic> recipients,
        FormulaContextMode formulaContextMode,
        string durationFormula,
        float sourceDuration)
    {
        if (recipients == null)
        {
            return;
        }

        for (int i = 0; i < recipients.Count; i++)
        {
            UnitLogic target = recipients[i];
            if (target == null || !target.IsAlive)
            {
                continue;
            }

            float duration = sourceDuration;
            if (formulaContextMode == FormulaContextMode.Target)
            {
                UnitLogic formulaUnit = GetFormulaContextUnit(formulaContextMode, source, target);
                if (!TryEvaluateControlImmunityDuration(skill, durationFormula, formulaUnit, out duration))
                {
                    continue;
                }
            }

            target.ApplyControlImmunity(duration);
        }
    }

    private bool TryEvaluateControlImmunityDuration(
        SkillDefinition skill,
        string durationFormula,
        UnitLogic formulaUnit,
        out float duration)
    {
        if (!TryEvaluateFormulaStrict(durationFormula, formulaUnit, out duration)
            || (!Mathf.Approximately(duration, -1f) && duration <= 0f))
        {
            WarnInvalidControlImmunityConfigOnce(
                skill,
                "requires a duration formula that evaluates to a positive number of seconds or -1 for the whole battle.");
            return false;
        }

        return true;
    }

    private void ApplyBounceShot(SkillDefinition skill, List<UnitLogic> targets)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count != 3)
        {
            WarnInvalidBounceShotConfigOnce(skill, "needs {BounceCount,BounceDamageFormula,ProjectileCount}.");
            return;
        }

        int bounceCount = ParseInt(parts[0], 0);
        string damageFormula = parts[1];
        int projectileCount = ParseInt(parts[2], 0);
        if (bounceCount <= 0 || projectileCount <= 0 || string.IsNullOrWhiteSpace(damageFormula))
        {
            WarnInvalidBounceShotConfigOnce(skill, "requires positive BounceCount and ProjectileCount plus a BounceDamageFormula.");
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null || !target.IsAlive)
            {
                continue;
            }

            if (!pendingBounceShotsByUnit.TryGetValue(target, out Queue<BounceShotCharge> pendingShots))
            {
                pendingShots = new Queue<BounceShotCharge>();
                pendingBounceShotsByUnit[target] = pendingShots;
            }

            for (int projectileIndex = 0; projectileIndex < projectileCount; projectileIndex++)
            {
                pendingShots.Enqueue(new BounceShotCharge(skill, bounceCount, damageFormula));
            }
        }
    }

    public bool TryConsumeBounceShot(UnitLogic shooter, out int bounceCount, out float bounceDamage)
    {
        bounceCount = 0;
        bounceDamage = 0f;
        if (shooter == null
            || !pendingBounceShotsByUnit.TryGetValue(shooter, out Queue<BounceShotCharge> pendingShots)
            || pendingShots.Count == 0)
        {
            return false;
        }

        BounceShotCharge charge = pendingShots.Dequeue();
        if (pendingShots.Count == 0)
        {
            pendingBounceShotsByUnit.Remove(shooter);
        }

        bounceDamage = EvaluateFormula(charge.DamageFormula, shooter, 0f);
        if (bounceDamage <= 0f)
        {
            WarnInvalidBounceShotConfigOnce(charge.Skill, "has a BounceDamageFormula that does not evaluate to a positive value when the shot is fired.");
            bounceDamage = 0f;
            return false;
        }

        bounceCount = charge.BounceCount;
        return true;
    }

    private void ApplyMultiTargetShot(SkillDefinition skill, List<UnitLogic> targets)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count != 3)
        {
            WarnInvalidMultiTargetShotConfigOnce(skill, "needs {ShotCount,MaxTargetCount,FirepowerPercentageFormula}.");
            return;
        }

        if (!int.TryParse(CleanCell(parts[0]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int shotCount)
            || !int.TryParse(CleanCell(parts[1]), NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxTargetCount)
            || shotCount <= 0
            || maxTargetCount <= 0
            || string.IsNullOrWhiteSpace(parts[2]))
        {
            WarnInvalidMultiTargetShotConfigOnce(
                skill,
                "requires positive integer ShotCount and MaxTargetCount plus a FirepowerPercentageFormula.");
            return;
        }

        string damagePercentageFormula = parts[2];
        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target == null || !target.IsAlive)
            {
                continue;
            }

            if (!pendingMultiTargetShotsByUnit.TryGetValue(target, out Queue<MultiTargetShotCharge> pendingShots))
            {
                pendingShots = new Queue<MultiTargetShotCharge>();
                pendingMultiTargetShotsByUnit[target] = pendingShots;
            }

            for (int shotIndex = 0; shotIndex < shotCount; shotIndex++)
            {
                pendingShots.Enqueue(new MultiTargetShotCharge(skill, maxTargetCount, damagePercentageFormula));
            }
        }
    }

    public bool TryConsumeMultiTargetShot(UnitLogic shooter, out int maxTargetCount, out float firepowerPercentage)
    {
        maxTargetCount = 1;
        firepowerPercentage = 100f;
        if (shooter == null
            || !pendingMultiTargetShotsByUnit.TryGetValue(shooter, out Queue<MultiTargetShotCharge> pendingShots)
            || pendingShots.Count == 0)
        {
            return false;
        }

        MultiTargetShotCharge charge = pendingShots.Dequeue();
        if (pendingShots.Count == 0)
        {
            pendingMultiTargetShotsByUnit.Remove(shooter);
        }

        if (!TryEvaluateFormulaStrict(charge.DamagePercentageFormula, shooter, out firepowerPercentage)
            || firepowerPercentage <= 0f)
        {
            WarnInvalidMultiTargetShotConfigOnce(
                charge.Skill,
                "has a FirepowerPercentageFormula that does not evaluate to a positive value when the shot is fired; this charge falls back to a normal 100% single-target shot.");
            maxTargetCount = 1;
            firepowerPercentage = 100f;
            return true;
        }

        maxTargetCount = charge.MaxTargetCount;
        return true;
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
        if (!TryParseDirectOrAreaEffect(skill, out string amountFormula, out string radiusFormula, out AreaRelation relation, out bool isArea))
        {
            return;
        }

        float sourceAmount = formulaContextMode == FormulaContextMode.Source ? EvaluateFormula(amountFormula, source, 0f) : 0f;
        if (!isArea)
        {
            ApplyDamageToRecipients(source, targets, damageTrack, formulaContextMode, amountFormula, sourceAmount);
            return;
        }

        for (int centerIndex = 0; centerIndex < targets.Count; centerIndex++)
        {
            UnitLogic center = targets[centerIndex];
            if (center == null || !center.IsAlive)
            {
                continue;
            }

            UnitLogic radiusFormulaUnit = GetFormulaContextUnit(formulaContextMode, source, center);
            if (!TryEvaluateFormulaStrict(radiusFormula, radiusFormulaUnit, out float radius) || radius < 0f)
            {
                WarnInvalidAreaConfigOnce(skill, "requires a radius formula that evaluates to zero or a positive number of grid cells.");
                continue;
            }

            List<UnitLogic> recipients = new List<UnitLogic>();
            CollectAreaRecipients(source, center, radius, relation, recipients);
            ApplyDamageToRecipients(source, recipients, damageTrack, formulaContextMode, amountFormula, sourceAmount);
        }
    }

    private void ApplyDamageToRecipients(
        UnitLogic source,
        List<UnitLogic> recipients,
        AttackDamageTrack damageTrack,
        FormulaContextMode formulaContextMode,
        string amountFormula,
        float sourceAmount)
    {
        if (source == null || recipients == null)
        {
            return;
        }

        float penetrationPercent = damageTrack == AttackDamageTrack.Bayonet ? source.bayonetPenPct : source.firePenPct;
        float flatPenetration = damageTrack == AttackDamageTrack.Bayonet ? source.bayonetPenFlat : source.firePenFlat;
        for (int i = 0; i < recipients.Count; i++)
        {
            UnitLogic target = recipients[i];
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

    private bool TryParseDirectOrAreaEffect(
        SkillDefinition skill,
        out string valueFormula,
        out string radiusFormula,
        out AreaRelation relation,
        out bool isArea)
    {
        return TryParseDirectOrAreaEffect(
            skill,
            AreaRelation.Enemy,
            out valueFormula,
            out radiusFormula,
            out relation,
            out isArea);
    }

    private bool TryParseDirectOrAreaEffect(
        SkillDefinition skill,
        AreaRelation defaultRelation,
        out string valueFormula,
        out string radiusFormula,
        out AreaRelation relation,
        out bool isArea)
    {
        valueFormula = string.Empty;
        radiusFormula = string.Empty;
        relation = defaultRelation;
        isArea = false;

        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count < 1 || parts.Count > 3 || string.IsNullOrWhiteSpace(parts[0]))
        {
            WarnInvalidAreaConfigOnce(skill, "requires {ValueFormula} or {ValueFormula,RadiusFormula[,Enemy|Ally|All|Self]}.");
            return false;
        }

        valueFormula = parts[0];
        if (parts.Count == 1)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(parts[1]))
        {
            WarnInvalidAreaConfigOnce(skill, "requires a radius formula when area mode is used.");
            return false;
        }

        radiusFormula = parts[1];
        isArea = true;
        if (parts.Count == 3 && !TryParseAreaRelation(parts[2], out relation))
        {
            WarnInvalidAreaConfigOnce(skill, "has an unknown area relation. Use Enemy, Ally, All, or Self.");
            return false;
        }

        return true;
    }

    private static bool TryParseAreaRelation(string value, out AreaRelation relation)
    {
        switch (NormalizeKey(value))
        {
            case "enemy":
            case "enemies":
                relation = AreaRelation.Enemy;
                return true;
            case "ally":
            case "allies":
            case "friendly":
                relation = AreaRelation.Ally;
                return true;
            case "all":
            case "everyone":
                relation = AreaRelation.All;
                return true;
            case "self":
            case "source":
                relation = AreaRelation.Self;
                return true;
            default:
                relation = AreaRelation.Enemy;
                return false;
        }
    }

    private void CollectAreaRecipients(
        UnitLogic source,
        UnitLogic center,
        float radiusInGridCells,
        AreaRelation relation,
        List<UnitLogic> result)
    {
        result.Clear();
        if (source == null || center == null || radiusInGridCells < 0f)
        {
            return;
        }

        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic candidate = activeUnits[i];
            if (candidate == null
                || !candidate.IsAlive
                || (!IsBattlefieldUnit(candidate) && !candidate.IsSummoned)
                || !MatchesAreaRelation(source, candidate, relation)
                || GetGridDistance(center.transform.position, candidate.transform.position) > radiusInGridCells + 0.0001f)
            {
                continue;
            }

            AddUniqueUnit(result, candidate);
        }
    }

    private bool MatchesAreaRelation(UnitLogic source, UnitLogic candidate, AreaRelation relation)
    {
        switch (relation)
        {
            case AreaRelation.Enemy:
                return IsHostile(source, candidate);
            case AreaRelation.Ally:
                return source != null && candidate != null && source.faction == candidate.faction;
            case AreaRelation.All:
                return true;
            case AreaRelation.Self:
                return candidate == source;
            default:
                return false;
        }
    }

    private float GetGridDistance(Vector3 firstWorldPosition, Vector3 secondWorldPosition)
    {
        GridManager gridManager = GridManager.Instance;
        Transform battlefield = gridManager != null ? gridManager.battlefieldContainer : null;
        if (battlefield != null)
        {
            firstWorldPosition = battlefield.InverseTransformPoint(firstWorldPosition);
            secondWorldPosition = battlefield.InverseTransformPoint(secondWorldPosition);
        }

        return Vector2.Distance(firstWorldPosition, secondWorldPosition);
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

    private void ResolveTargets(int targetType, UnitLogic source, UnitLogic eventTarget, List<UnitLogic> result, SharedRandomTargetState sharedTargetState = null)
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
            case TargetLowestHealthAlly:
                AddUniqueUnit(result, FindLowestHealthFriendly(source));
                break;
            case TargetNearestAlly:
                UnitLogic nearestAlly = FindNearestFriendly(source);
                AddUniqueUnit(result, nearestAlly);
                break;
            case TargetRandomAlly:
                UnitLogic randomAlly = FindRandomFriendly(source);
                AddUniqueUnit(result, randomAlly);
                break;
            case TargetSharedRandomAlly:
                ResolveSharedRandomFriendly(source, sharedTargetState, result);
                break;
            case TargetCurrentAttackTarget:
                if (eventTarget != null && eventTarget.IsAlive && IsHostile(source, eventTarget))
                {
                    AddUniqueUnit(result, eventTarget);
                }
                break;
            case TargetDamagingEnemy:
                if (eventTarget != null && eventTarget.IsAlive && IsHostile(source, eventTarget))
                {
                    AddUniqueUnit(result, eventTarget);
                }
                break;
            case TargetFarthestEnemy:
                AddUniqueUnit(result, FindFarthestEnemy(source));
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

    private UnitLogic FindLowestHealthFriendly(UnitLogic source)
    {
        CollectFriendlyUnits(source, false, scratchUnits);
        UnitLogic lowestHealthAlly = null;
        int lowestCurrentHp = int.MaxValue;
        for (int i = 0; i < scratchUnits.Count; i++)
        {
            UnitLogic unit = scratchUnits[i];
            if (unit != null && unit.CurrentHp < lowestCurrentHp)
            {
                lowestHealthAlly = unit;
                lowestCurrentHp = unit.CurrentHp;
            }
        }

        return lowestHealthAlly;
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

    private UnitLogic FindFarthestEnemy(UnitLogic source)
    {
        if (source == null)
        {
            return null;
        }

        CollectEnemyUnits(source, scratchUnits);
        UnitLogic farthest = null;
        float farthestDistance = float.MinValue;
        for (int i = 0; i < scratchUnits.Count; i++)
        {
            UnitLogic candidate = scratchUnits[i];
            if (candidate == null)
            {
                continue;
            }

            float distance = Vector2.Distance(source.transform.position, candidate.transform.position);
            if (distance > farthestDistance)
            {
                farthest = candidate;
                farthestDistance = distance;
            }
        }

        return farthest;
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

    private void ResolveSharedRandomFriendly(UnitLogic source, SharedRandomTargetState sharedTargetState, List<UnitLogic> result)
    {
        if (sharedTargetState == null)
        {
            AddUniqueUnit(result, FindRandomFriendly(source));
            return;
        }

        if (!sharedTargetState.HasResolved)
        {
            sharedTargetState.HasResolved = true;
            sharedTargetState.Target = FindRandomFriendly(source);
        }

        if (sharedTargetState.Target != null && sharedTargetState.Target.IsAlive)
        {
            AddUniqueUnit(result, sharedTargetState.Target);
        }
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
        return ReadTriggerKindValue(skill != null ? skill.TriggerType : string.Empty);
    }

    private static bool TryReadReceivedAttackInterval(SkillDefinition skill, out int interval)
    {
        interval = 0;
        List<string> parts = SplitTopLevel(skill != null ? skill.TriggerType : string.Empty);
        return parts.Count == 2
            && int.TryParse(CleanCell(parts[1]), NumberStyles.Integer, CultureInfo.InvariantCulture, out interval)
            && interval > 0;
    }

    private void WarnInvalidReceivedAttackTriggerConfigOnce(SkillDefinition skill, string message)
    {
        string skillId = skill != null && !string.IsNullOrWhiteSpace(skill.SkillID)
            ? skill.SkillID.Trim()
            : "<unnamed TriggerType 15>";
        string effectId = skill != null && !string.IsNullOrWhiteSpace(skill.EffectId)
            ? skill.EffectId.Trim()
            : skillId;
        if (warnedInvalidReceivedAttackTriggerConfigs.Add(effectId + ":" + message))
        {
            Debug.LogWarning("[SkillRuntime] TriggerType 15 skill " + skillId + " " + message);
        }
    }

    private float ReadTriggerNumber(SkillDefinition skill, float fallback)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.TriggerType : string.Empty);
        return parts.Count > 1 ? ParseFloat(parts[1], fallback) : fallback;
    }

    private static List<SkillTriggerBranch> BuildTriggerBranchesForCell(string cellKey, IReadOnlyList<SkillDefinition> definitions)
    {
        List<SkillTriggerBranch> branches = new List<SkillTriggerBranch>();
        if (definitions == null)
        {
            return branches;
        }

        Dictionary<string, SkillTriggerBranch> branchBySignature =
            new Dictionary<string, SkillTriggerBranch>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < definitions.Count; i++)
        {
            SkillDefinition definition = definitions[i];
            if (definition == null)
            {
                continue;
            }

            string signature = BuildTriggerSignature(definition.TriggerType);
            if (!branchBySignature.TryGetValue(signature, out SkillTriggerBranch branch))
            {
                string branchKey = (string.IsNullOrWhiteSpace(cellKey) ? "SkillCell" : cellKey)
                    + ":"
                    + branches.Count.ToString(CultureInfo.InvariantCulture);
                branch = new SkillTriggerBranch(branchKey, signature, ReadTriggerKindValue(definition.TriggerType));
                branchBySignature[signature] = branch;
                branches.Add(branch);
            }

            branch.Effects.Add(definition);
        }

        return branches;
    }

    private static string BuildTriggerSignature(string triggerType)
    {
        List<string> parts = SplitTopLevel(triggerType);
        if (parts.Count == 0)
        {
            return TriggerBattleStart.ToString(CultureInfo.InvariantCulture);
        }

        for (int i = 0; i < parts.Count; i++)
        {
            parts[i] = CleanCell(parts[i]);
        }

        return string.Join("\u001F", parts.ToArray());
    }

    private static int ReadTriggerKindValue(string triggerType)
    {
        List<string> parts = SplitTopLevel(triggerType);
        return parts.Count > 0 ? ParseInt(parts[0], TriggerBattleStart) : TriggerBattleStart;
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

    private bool CanCollectSkillDebugLogs()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        return enableSkillEffectLogs;
#else
        return false;
#endif
    }

    private SkillDebugTrace BeginSkillDebugTrace(
        SkillTriggerBranch branch,
        SkillBranchState state,
        UnitLogic source,
        UnitLogic eventTarget,
        int resolutionPhase,
        TraitSkillRuntime traitRuntime)
    {
        if (!CanCollectSkillDebugLogs() || branch == null || state == null)
        {
            return null;
        }

        if (resolutionPhase == 1 && state.PendingDebugTrace != null)
        {
            SkillDebugTrace pending = state.PendingDebugTrace;
            state.PendingDebugTrace = null;
            return pending;
        }

        if (!MatchesSkillDebugFilters(branch, source, traitRuntime))
        {
            return null;
        }

        return new SkillDebugTrace(
            branch,
            source,
            eventTarget,
            traitRuntime,
            Mathf.Max(0f, Time.time - battleStartedAt),
            activeSkillDebugTrace != null ? activeSkillDebugTrace.BuildCauseLabel() : string.Empty);
    }

    private bool MatchesSkillDebugFilters(SkillTriggerBranch branch, UnitLogic source, TraitSkillRuntime traitRuntime)
    {
        string skillFilter = skillLogSkillIdFilter != null ? skillLogSkillIdFilter.Trim() : string.Empty;
        if (!string.IsNullOrWhiteSpace(skillFilter))
        {
            bool skillMatched = false;
            for (int i = 0; i < branch.Effects.Count; i++)
            {
                SkillDefinition effect = branch.Effects[i];
                if (effect != null && string.Equals(effect.SkillID, skillFilter, StringComparison.OrdinalIgnoreCase))
                {
                    skillMatched = true;
                    break;
                }
            }

            if (!skillMatched)
            {
                return false;
            }
        }

        string chessFilter = skillLogChessIdFilter != null ? skillLogChessIdFilter.Trim() : string.Empty;
        if (string.IsNullOrWhiteSpace(chessFilter))
        {
            return true;
        }

        if (UnitMatchesSkillDebugChessId(source, chessFilter))
        {
            return true;
        }

        if (traitRuntime != null)
        {
            for (int i = 0; i < traitRuntime.QualifyingUnits.Count; i++)
            {
                if (UnitMatchesSkillDebugChessId(traitRuntime.QualifyingUnits[i], chessFilter))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool UnitMatchesSkillDebugChessId(UnitLogic unit, string chessId)
    {
        return unit != null
            && unit.unitDataConfig != null
            && string.Equals(unit.unitDataConfig.chessId, chessId, StringComparison.OrdinalIgnoreCase);
    }

    private void CompleteSkillDebugTrace(SkillChainExecution execution)
    {
        if (execution == null)
        {
            return;
        }

        CompleteSkillDebugTrace(
            execution.Branch,
            execution.State,
            execution.ResolutionPhase,
            execution.DebugTrace);
    }

    private void CompleteSkillDebugTrace(
        SkillTriggerBranch branch,
        SkillBranchState state,
        int resolutionPhase,
        SkillDebugTrace debugTrace)
    {
        if (debugTrace == null || state == null || branch == null)
        {
            return;
        }

        if (resolutionPhase == 0 && BranchHasResolutionPhaseEffect(branch, 1))
        {
            state.PendingDebugTrace = debugTrace;
            return;
        }

        if (debugTrace.Outcomes.Count == 0)
        {
            debugTrace.AddOutcome(false, null, "没有执行任何可用效果");
        }

        EmitSkillDebugTrace(debugTrace);
    }

    private void AddSkillDebugSuccess(SkillDebugTrace trace, SkillDefinition skill, string detail)
    {
        if (trace != null)
        {
            trace.AddOutcome(true, skill, detail);
        }
    }

    private void AddSkillDebugFailure(SkillDebugTrace trace, SkillDefinition skill, string detail)
    {
        if (trace != null)
        {
            trace.AddOutcome(false, skill, detail);
        }
    }

    private void EmitBlockedUnitSkillBranches(UnitLogic source, int triggerType, UnitLogic eventTarget, string reason)
    {
        if (!CanCollectSkillDebugLogs() || source == null)
        {
            return;
        }

        UnitSkillRuntime runtime = EnsureRuntimeBook(source);
        if (runtime == null)
        {
            return;
        }

        for (int i = 0; i < runtime.Branches.Count; i++)
        {
            SkillTriggerBranch branch = runtime.Branches[i];
            if (branch != null && branch.TriggerKind == triggerType)
            {
                EmitBlockedSkillBranch(branch, runtime.GetBranchState(branch), source, eventTarget, null, reason);
            }
        }
    }

    private void EmitBlockedSkillBranch(
        SkillTriggerBranch branch,
        SkillBranchState state,
        UnitLogic source,
        UnitLogic eventTarget,
        TraitSkillRuntime traitRuntime,
        string reason)
    {
        if (!CanCollectSkillDebugLogs() || branch == null || state == null)
        {
            return;
        }

        SkillDebugTrace trace = BeginSkillDebugTrace(branch, state, source, eventTarget, -1, traitRuntime);
        if (trace == null)
        {
            return;
        }

        trace.AddOutcome(false, branch.Effects.Count > 0 ? branch.Effects[0] : null, reason);
        EmitSkillDebugTrace(trace);
    }

    private void EmitSkillDebugTrace(SkillDebugTrace trace)
    {
        if (trace == null || !CanCollectSkillDebugLogs())
        {
            return;
        }

        int successes = 0;
        int failures = 0;
        for (int i = 0; i < trace.Outcomes.Count; i++)
        {
            if (trace.Outcomes[i].Applied)
            {
                successes++;
            }
            else
            {
                failures++;
            }
        }

        string status = successes > 0 && failures > 0
            ? "技能部分生效"
            : successes > 0 ? "技能生效" : "技能未生效";
        StringBuilder builder = new StringBuilder();
        builder.Append('[').Append(status).Append(']');
        builder.Append("[战斗 ").Append(trace.BattleSeconds.ToString("0.00", CultureInfo.InvariantCulture)).Append(" 秒] ");
        builder.Append(trace.BuildSourceLabel());
        builder.Append("｜").Append(trace.BuildSkillIdLabel());
        builder.Append("｜").Append(GetSkillDebugTriggerLabel(trace.Branch != null ? trace.Branch.TriggerKind : 0));
        if (!string.IsNullOrWhiteSpace(trace.CauseLabel))
        {
            builder.Append("｜由 ").Append(trace.CauseLabel).Append(" 引发");
        }

        for (int i = 0; i < trace.Outcomes.Count; i++)
        {
            SkillDebugOutcome outcome = trace.Outcomes[i];
            builder.Append('\n').Append("- ");
            builder.Append(outcome.Applied ? "成功" : "未生效");
            if (outcome.Skill != null)
            {
                builder.Append(" [").Append(GetSkillDebugEffectLabel(outcome.Skill)).Append(']');
            }

            builder.Append("：").Append(outcome.Detail);
        }

        UnityEngine.Object context = trace.Source != null ? (UnityEngine.Object)trace.Source : this;
        Debug.Log(builder.ToString(), context);
    }

    private static string GetSkillDebugTriggerLabel(int triggerType)
    {
        switch (triggerType)
        {
            case TriggerBattleStart: return "战斗开始触发";
            case TriggerPeriodic: return "周期触发";
            case TriggerEveryNFire: return "每 N 次射击触发";
            case TriggerDamaged: return "受伤触发";
            case TriggerEveryNBayonet: return "每 N 次白刃触发";
            case TriggerKill: return "击杀触发";
            case TriggerDeath: return "死亡触发";
            case TriggerCriticalAttack: return "暴击触发";
            case TriggerBattleEnd: return "战斗结束触发";
            case TriggerVictory: return "胜利触发";
            case TriggerDefeat: return "失败触发";
            case TriggerPassive: return "常驻被动";
            case TriggerContactEnemy: return "接敌触发";
            case TriggerEveryNAttack: return "每 N 次攻击触发";
            case TriggerEveryNReceivedAttack: return "每受到 N 次普通攻击触发";
            default: return "触发类型 " + triggerType.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static string GetSkillDebugEffectLabel(SkillDefinition skill)
    {
        if (skill == null)
        {
            return "未知效果";
        }

        string effectName;
        switch (skill.EffectType)
        {
            case EffectModifyAttribute: effectName = "属性修改"; break;
            case EffectRecoverResource: effectName = "资源恢复"; break;
            case EffectFireDamage: effectName = "火力伤害"; break;
            case EffectBayonetDamage: effectName = "白刃伤害"; break;
            case EffectCustomMechanism: effectName = GetSkillDebugCustomMechanismLabel(skill); break;
            case EffectFollowupProjectile: effectName = "追击子弹"; break;
            case EffectStun: effectName = "眩晕"; break;
            case EffectBounceShot: effectName = "弹射射击充能"; break;
            case EffectFixedCharge: effectName = "定点冲锋"; break;
            case EffectControlImmunity: effectName = "控制免疫"; break;
            case EffectMultiTargetShot: effectName = "多目标射击充能"; break;
            default: effectName = "EffectType " + skill.EffectType.ToString(CultureInfo.InvariantCulture); break;
        }

        string skillId = string.IsNullOrWhiteSpace(skill.SkillID) ? "无 SkillID" : skill.SkillID.Trim();
        return skillId + " / " + effectName;
    }

    private static string GetSkillDebugCustomMechanismLabel(SkillDefinition skill)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        string mechanism = parts.Count > 0 ? NormalizeKey(parts[0]) : string.Empty;
        switch (mechanism)
        {
            case "shield":
            case "temporaryshield":
            case "301": return "临时护盾";
            case "damage":
            case "firedamage":
            case "fire":
            case "201": return "火力伤害";
            case "bayonetdamage":
            case "bayonet":
            case "melee":
            case "202": return "白刃伤害";
            case "summon":
            case "summonunit":
            case "302": return "召唤";
            case "revive":
            case "reviveunit":
            case "303": return "复活";
            case "killstack":
            case "killstacking":
            case "305": return "击杀叠层";
            case "distanceattackamp":
            case "distanceattackamplifier": return "距离增伤";
            case "armorbreak": return "破甲";
            case "selfdestruct":
            case "selfdestruction": return "自爆";
            default: return string.IsNullOrWhiteSpace(mechanism) ? "自定义机制" : mechanism;
        }
    }

    private static string FormatSkillDebugUnit(UnitLogic unit)
    {
        if (unit == null)
        {
            return "未知单位";
        }

        string displayName = unit.GetDisplayName();
        string chessId = unit.unitDataConfig != null ? unit.unitDataConfig.chessId : string.Empty;
        if (string.IsNullOrWhiteSpace(chessId))
        {
            return displayName;
        }

        return displayName + "（" + chessId.Trim() + "）";
    }

    private void InvokeTraitSummonWithDebug(SkillChainExecution execution, SkillDefinition skill)
    {
        if (execution == null)
        {
            return;
        }

        SkillDebugTrace previousDebugTrace = activeSkillDebugTrace;
        try
        {
            activeSkillDebugTrace = execution.DebugTrace;
            SkillDebugEffectSnapshot before = execution.DebugTrace != null ? CaptureSkillDebugEffectSnapshot(execution.DebugTrace) : null;
            ApplyTraitSummon(execution.TraitRuntime, skill, execution.Source, execution.EventTarget);
            RecordSkillDebugEffect(
                execution.DebugTrace,
                skill,
                execution.Source,
                new List<UnitLogic> { execution.Source },
                execution.EventTarget,
                before);
        }
        finally
        {
            activeSkillDebugTrace = previousDebugTrace;
        }
    }

    private SkillDebugEffectSnapshot CaptureSkillDebugEffectSnapshot(SkillDebugTrace trace)
    {
        SkillDebugEffectSnapshot snapshot = new SkillDebugEffectSnapshot();
        snapshot.TraceOutcomeCount = trace != null ? trace.Outcomes.Count : 0;
        snapshot.PendingBounceShots = CountPendingBounceShots();
        snapshot.PendingMultiTargetShots = CountPendingMultiTargetShots();
        for (int i = 0; i < activeStatModifiers.Count; i++)
        {
            ActiveStatModifier modifier = activeStatModifiers[i];
            if (modifier != null)
            {
                snapshot.StatModifiers[modifier.IdentityKey] = new SkillDebugTimedStackState(
                    modifier.StackCount,
                    modifier.RemainingSeconds,
                    modifier.SnapshotAmount);
            }
        }

        for (int i = 0; i < activeArmorBreaks.Count; i++)
        {
            ActiveArmorBreak armorBreak = activeArmorBreaks[i];
            if (armorBreak != null)
            {
                snapshot.ArmorBreaks[armorBreak.IdentityKey] = new SkillDebugTimedStackState(
                    armorBreak.StackCount,
                    armorBreak.RemainingSeconds,
                    armorBreak.SnapshotAmount);
            }
        }

        IReadOnlyList<UnitLogic> activeUnits = UnitLogic.ActiveUnits;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic unit = activeUnits[i];
            if (unit == null)
            {
                continue;
            }

            SkillDebugUnitState state = new SkillDebugUnitState(unit);
            snapshot.Units[state.InstanceId] = state;
        }

        return snapshot;
    }

    private int CountPendingBounceShots()
    {
        int count = 0;
        foreach (KeyValuePair<UnitLogic, Queue<BounceShotCharge>> pair in pendingBounceShotsByUnit)
        {
            if (pair.Value != null)
            {
                count += pair.Value.Count;
            }
        }

        return count;
    }

    private int CountPendingMultiTargetShots()
    {
        int count = 0;
        foreach (KeyValuePair<UnitLogic, Queue<MultiTargetShotCharge>> pair in pendingMultiTargetShotsByUnit)
        {
            if (pair.Value != null)
            {
                count += pair.Value.Count;
            }
        }

        return count;
    }

    private void RecordSkillDebugEffect(
        SkillDebugTrace trace,
        SkillDefinition skill,
        UnitLogic source,
        List<UnitLogic> targets,
        UnitLogic eventTarget,
        SkillDebugEffectSnapshot before)
    {
        if (trace == null || skill == null || before == null)
        {
            return;
        }

        if (trace.Outcomes.Count > before.TraceOutcomeCount)
        {
            return;
        }

        SkillDebugEffectSnapshot after = CaptureSkillDebugEffectSnapshot(trace);
        List<string> details = new List<string>();
        bool applied = BuildSkillDebugEffectDetails(skill, source, targets, eventTarget, before, after, details);
        if (details.Count == 0)
        {
            details.Add(applied
                ? "效果已执行"
                : targets == null || targets.Count == 0
                    ? "没有合法目标"
                    : "目标状态没有变化（数值为 0、已达上限、被免疫或条件不满足）");
        }

        trace.AddOutcome(applied, skill, string.Join("；", details.ToArray()));
        if (applied && skill.EffectType == EffectStun)
        {
            AppendSkillDebugImmuneTargetFailures(trace, skill, targets, before);
        }
    }

    private void AppendSkillDebugImmuneTargetFailures(
        SkillDebugTrace trace,
        SkillDefinition skill,
        List<UnitLogic> targets,
        SkillDebugEffectSnapshot before)
    {
        if (trace == null || targets == null || before == null)
        {
            return;
        }

        if (TryParseDirectOrAreaEffect(skill, out _, out _, out _, out bool isArea) && isArea)
        {
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            UnitLogic target = targets[i];
            if (target != null
                && before.Units.TryGetValue(target.GetInstanceID(), out SkillDebugUnitState targetBefore)
                && targetBefore.ControlImmune)
            {
                trace.AddOutcome(false, skill, targetBefore.DisplayLabel + "：拥有控制免疫，眩晕未生效");
            }
        }
    }

    private bool BuildSkillDebugEffectDetails(
        SkillDefinition skill,
        UnitLogic source,
        List<UnitLogic> targets,
        UnitLogic eventTarget,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        switch (skill.EffectType)
        {
            case EffectModifyAttribute:
                if (AppendSkillDebugAttributeChanges(skill, before, after, details))
                {
                    return true;
                }

                if (DidSkillDebugTimedStackStateChange(before.StatModifiers, after.StatModifiers))
                {
                    details.Add("属性数值未改变，但效果层数或持续时间已刷新");
                    return true;
                }

                return false;
            case EffectRecoverResource:
                return AppendSkillDebugRecoveryChanges(skill, before, after, details);
            case EffectFireDamage:
            case EffectBayonetDamage:
                return AppendSkillDebugHealthChanges(before, after, details);
            case EffectCustomMechanism:
                return AppendSkillDebugCustomMechanismChanges(skill, source, targets, before, after, details);
            case EffectFollowupProjectile:
                return AppendSkillDebugFollowupProjectile(skill, source, eventTarget, details);
            case EffectStun:
                return AppendSkillDebugStunChanges(before, after, details);
            case EffectBounceShot:
                return AppendSkillDebugQueueChange(
                    before.PendingBounceShots,
                    after.PendingBounceShots,
                    "弹射射击充能",
                    details);
            case EffectFixedCharge:
                return AppendSkillDebugFixedChargeChange(source, before, after, details);
            case EffectControlImmunity:
                return AppendSkillDebugControlImmunityChanges(before, after, details);
            case EffectMultiTargetShot:
                return AppendSkillDebugQueueChange(
                    before.PendingMultiTargetShots,
                    after.PendingMultiTargetShots,
                    "多目标射击充能",
                    details);
            default:
                return false;
        }
    }

    private bool AppendSkillDebugCustomMechanismChanges(
        SkillDefinition skill,
        UnitLogic source,
        List<UnitLogic> targets,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        string mechanism = parts.Count > 0 ? NormalizeKey(parts[0]) : string.Empty;
        switch (mechanism)
        {
            case "shield":
            case "temporaryshield":
            case "301":
                return AppendSkillDebugShieldChanges(before, after, details);
            case "damage":
            case "firedamage":
            case "fire":
            case "201":
            case "bayonetdamage":
            case "bayonet":
            case "melee":
            case "202":
            case "selfdestruct":
            case "selfdestruction":
                return AppendSkillDebugHealthChanges(before, after, details);
            case "summon":
            case "summonunit":
            case "302":
                return AppendSkillDebugSummonChanges(before, after, details);
            case "revive":
            case "reviveunit":
            case "303":
                if (AppendSkillDebugReviveChanges(before, after, details))
                {
                    return true;
                }

                if (targets != null)
                {
                    for (int i = 0; i < targets.Count; i++)
                    {
                        if (targets[i] != null && !targets[i].IsAlive)
                        {
                            details.Add("已安排延迟复活 " + FormatSkillDebugUnit(targets[i]));
                            return true;
                        }
                    }
                }

                return false;
            case "killstack":
            case "killstacking":
            case "305":
                return AppendSkillDebugNamedStatChanges(new[] { "firedamage", "bayonetdamage" }, before, after, details);
            case "distanceattackamp":
            case "distanceattackamplifier":
                if (targets != null && targets.Count > 0)
                {
                    details.Add("已为 " + targets.Count.ToString(CultureInfo.InvariantCulture) + " 个目标更新距离增伤");
                    return true;
                }

                return false;
            case "armorbreak":
                if (AppendSkillDebugNamedStatChanges(new[] { "armor", "bayonetarmor" }, before, after, details))
                {
                    return true;
                }

                if (DidSkillDebugTimedStackStateChange(before.ArmorBreaks, after.ArmorBreaks))
                {
                    details.Add("护甲数值未继续下降，但破甲层数或持续时间已刷新");
                    return true;
                }

                return false;
            default:
                return false;
        }
    }

    private bool AppendSkillDebugAttributeChanges(
        SkillDefinition skill,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        if (parts.Count == 0)
        {
            return false;
        }

        return AppendSkillDebugNamedStatChanges(new[] { NormalizeKey(parts[0]) }, before, after, details);
    }

    private bool AppendSkillDebugRecoveryChanges(
        SkillDefinition skill,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        List<string> parts = SplitTopLevel(skill != null ? skill.EffectParams : string.Empty);
        string resource = parts.Count > 0 ? NormalizeKey(parts[0]) : string.Empty;
        return resource == "ammo" || resource == "currentammo"
            ? AppendSkillDebugNamedStatChanges(new[] { "currentammo" }, before, after, details)
            : AppendSkillDebugNamedStatChanges(new[] { "currenthp" }, before, after, details);
    }

    private bool AppendSkillDebugNamedStatChanges(
        IReadOnlyList<string> statNames,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        bool changed = false;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in before.Units)
        {
            if (!after.Units.TryGetValue(pair.Key, out SkillDebugUnitState next))
            {
                continue;
            }

            SkillDebugUnitState previous = pair.Value;
            for (int i = 0; i < statNames.Count; i++)
            {
                string statName = NormalizeKey(statNames[i]);
                if (!previous.TryGetStat(statName, out float oldValue)
                    || !next.TryGetStat(statName, out float newValue)
                    || Mathf.Approximately(oldValue, newValue))
                {
                    continue;
                }

                details.Add(
                    previous.DisplayLabel
                    + "："
                    + GetSkillDebugStatLabel(statName)
                    + " "
                    + FormatSkillDebugNumber(oldValue)
                    + " → "
                    + FormatSkillDebugNumber(newValue));
                changed = true;
            }
        }

        return changed;
    }

    private static string GetSkillDebugStatLabel(string statName)
    {
        switch (NormalizeKey(statName))
        {
            case "basehp":
            case "maxhp":
            case "hp": return "最大生命";
            case "currenthp":
            case "health": return "当前生命";
            case "armor": return "远程护甲";
            case "bayonetarmor": return "白刃护甲";
            case "critrate": return "暴击率";
            case "critdamage": return "暴击伤害";
            case "damage":
            case "firedamage": return "火力";
            case "firerate": return "射击间隔";
            case "attackspeed":
            case "firespeed": return "射击速度";
            case "attackrange":
            case "firerange": return "射程";
            case "maxammo":
            case "ammo": return "最大弹药";
            case "currentammo": return "当前弹药";
            case "ammospeed": return "弹药消耗";
            case "firepenpct": return "火力穿甲比例";
            case "firepenflat": return "火力固定穿甲";
            case "damageaoe": return "范围伤害";
            case "bayonetdamage": return "白刃伤害";
            case "bayonetspeed": return "白刃速度";
            case "bayonetrange": return "白刃射程";
            case "bayonetpenpct": return "白刃穿甲比例";
            case "bayonetpenflat": return "白刃固定穿甲";
            case "movespeed": return "移动速度";
            case "capturespeed": return "占线速度";
            case "threatvalue": return "威胁值";
            default: return statName;
        }
    }

    private static string FormatSkillDebugNumber(float value)
    {
        return value.ToString(Mathf.Approximately(value, Mathf.Round(value)) ? "0" : "0.###", CultureInfo.InvariantCulture);
    }

    private bool DidSkillDebugTimedStackStateChange(
        Dictionary<string, SkillDebugTimedStackState> before,
        Dictionary<string, SkillDebugTimedStackState> after)
    {
        if (before.Count != after.Count)
        {
            return true;
        }

        foreach (KeyValuePair<string, SkillDebugTimedStackState> pair in after)
        {
            if (!before.TryGetValue(pair.Key, out SkillDebugTimedStackState previous)
                || !previous.HasSameValues(pair.Value))
            {
                return true;
            }
        }

        return false;
    }

    private bool AppendSkillDebugHealthChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        bool changed = false;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in before.Units)
        {
            if (!after.Units.TryGetValue(pair.Key, out SkillDebugUnitState next))
            {
                if (pair.Value.Alive)
                {
                    details.Add(pair.Value.DisplayLabel + "：已离场");
                    changed = true;
                }

                continue;
            }

            SkillDebugUnitState previous = pair.Value;
            List<string> unitChanges = new List<string>();
            if (previous.Shield != next.Shield)
            {
                unitChanges.Add("护盾 " + previous.Shield + " → " + next.Shield);
            }

            if (previous.CurrentHp != next.CurrentHp)
            {
                unitChanges.Add("生命 " + previous.CurrentHp + " → " + next.CurrentHp);
            }

            if (previous.Alive && !next.Alive)
            {
                unitChanges.Add("死亡");
            }

            if (unitChanges.Count > 0)
            {
                details.Add(previous.DisplayLabel + "：" + string.Join("，", unitChanges.ToArray()));
                changed = true;
            }
        }

        return changed;
    }

    private bool AppendSkillDebugShieldChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        return AppendSkillDebugNamedStatChanges(new[] { "shield" }, before, after, details);
    }

    private bool AppendSkillDebugStunChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        bool changed = false;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in before.Units)
        {
            if (!after.Units.TryGetValue(pair.Key, out SkillDebugUnitState next))
            {
                continue;
            }

            SkillDebugUnitState previous = pair.Value;
            if ((!previous.Stunned && next.Stunned)
                || next.StunRemainingSeconds > previous.StunRemainingSeconds + 0.01f)
            {
                details.Add(
                    previous.DisplayLabel
                    + "：眩晕 "
                    + next.StunRemainingSeconds.ToString("0.##", CultureInfo.InvariantCulture)
                    + " 秒");
                changed = true;
            }
        }

        return changed;
    }

    private bool AppendSkillDebugControlImmunityChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        bool changed = false;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in before.Units)
        {
            if (!after.Units.TryGetValue(pair.Key, out SkillDebugUnitState next))
            {
                continue;
            }

            SkillDebugUnitState previous = pair.Value;
            bool durationExtended = next.ControlImmunityRemainingSeconds < 0f
                ? previous.ControlImmunityRemainingSeconds >= 0f
                : next.ControlImmunityRemainingSeconds > previous.ControlImmunityRemainingSeconds + 0.01f;
            if ((!previous.ControlImmune && next.ControlImmune) || durationExtended)
            {
                string duration = next.ControlImmunityRemainingSeconds < 0f
                    ? "持续到本场战斗结束"
                    : next.ControlImmunityRemainingSeconds.ToString("0.##", CultureInfo.InvariantCulture) + " 秒";
                details.Add(previous.DisplayLabel + "：获得控制免疫（" + duration + "）");
                changed = true;
            }
        }

        return changed;
    }

    private bool AppendSkillDebugQueueChange(int beforeCount, int afterCount, string label, List<string> details)
    {
        int added = afterCount - beforeCount;
        if (added <= 0)
        {
            return false;
        }

        details.Add("新增 " + added.ToString(CultureInfo.InvariantCulture) + " 层" + label);
        return true;
    }

    private bool AppendSkillDebugFixedChargeChange(
        UnitLogic source,
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        if (source == null)
        {
            return false;
        }

        int sourceId = source.GetInstanceID();
        if (before.Units.TryGetValue(sourceId, out SkillDebugUnitState previous)
            && after.Units.TryGetValue(sourceId, out SkillDebugUnitState next)
            && !previous.FixedCharging
            && next.FixedCharging)
        {
            details.Add(previous.DisplayLabel + "：开始定点冲锋");
            return true;
        }

        return false;
    }

    private bool AppendSkillDebugSummonChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        int spawned = 0;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in after.Units)
        {
            if (!before.Units.ContainsKey(pair.Key) && pair.Value.Summoned)
            {
                details.Add("生成 " + pair.Value.DisplayLabel);
                spawned++;
            }
        }

        return spawned > 0;
    }

    private bool AppendSkillDebugReviveChanges(
        SkillDebugEffectSnapshot before,
        SkillDebugEffectSnapshot after,
        List<string> details)
    {
        bool revived = false;
        foreach (KeyValuePair<int, SkillDebugUnitState> pair in before.Units)
        {
            if (after.Units.TryGetValue(pair.Key, out SkillDebugUnitState next)
                && !pair.Value.Alive
                && next.Alive)
            {
                details.Add(pair.Value.DisplayLabel + "：复活，生命 " + next.CurrentHp);
                revived = true;
            }
        }

        return revived;
    }

    private bool AppendSkillDebugFollowupProjectile(
        SkillDefinition skill,
        UnitLogic source,
        UnitLogic eventTarget,
        List<string> details)
    {
        if (source == null || source.bulletPrefab == null || eventTarget == null || !eventTarget.IsAlive)
        {
            return false;
        }

        float firepowerPercentage = EvaluateFormula(SingleFormulaParam(skill.EffectParams), source, 0f);
        if (firepowerPercentage <= 0f)
        {
            return false;
        }

        details.Add("已向 " + FormatSkillDebugUnit(eventTarget) + " 发射追击子弹");
        return true;
    }

    private sealed class SkillDebugEffectSnapshot
    {
        public readonly Dictionary<int, SkillDebugUnitState> Units = new Dictionary<int, SkillDebugUnitState>();
        public readonly Dictionary<string, SkillDebugTimedStackState> StatModifiers = new Dictionary<string, SkillDebugTimedStackState>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, SkillDebugTimedStackState> ArmorBreaks = new Dictionary<string, SkillDebugTimedStackState>(StringComparer.OrdinalIgnoreCase);
        public int PendingBounceShots;
        public int PendingMultiTargetShots;
        public int TraceOutcomeCount;
    }

    private sealed class SkillDebugTimedStackState
    {
        public readonly int StackCount;
        public readonly float RemainingSeconds;
        public readonly float SnapshotAmount;

        public SkillDebugTimedStackState(int stackCount, float remainingSeconds, float snapshotAmount)
        {
            StackCount = stackCount;
            RemainingSeconds = remainingSeconds;
            SnapshotAmount = snapshotAmount;
        }

        public bool HasSameValues(SkillDebugTimedStackState other)
        {
            return other != null
                && StackCount == other.StackCount
                && Mathf.Approximately(RemainingSeconds, other.RemainingSeconds)
                && Mathf.Approximately(SnapshotAmount, other.SnapshotAmount);
        }
    }

    private sealed class SkillDebugUnitState
    {
        public readonly int InstanceId;
        public readonly string DisplayLabel;
        public readonly bool Alive;
        public readonly bool Summoned;
        public readonly bool Stunned;
        public readonly bool ControlImmune;
        public readonly bool FixedCharging;
        public readonly float StunRemainingSeconds;
        public readonly float ControlImmunityRemainingSeconds;
        public readonly int Shield;
        public readonly int MaxHp;
        public readonly int CurrentHp;
        public readonly int Armor;
        public readonly int BayonetArmor;
        public readonly float CritRate;
        public readonly float CritDamage;
        public readonly int FireDamage;
        public readonly float FireRate;
        public readonly float FireSpeed;
        public readonly int FireRange;
        public readonly int MaxAmmo;
        public readonly int CurrentAmmo;
        public readonly int AmmoSpeed;
        public readonly float FirePenPct;
        public readonly float FirePenFlat;
        public readonly int DamageAoe;
        public readonly int BayonetDamage;
        public readonly float BayonetSpeed;
        public readonly int BayonetRange;
        public readonly float BayonetPenPct;
        public readonly float BayonetPenFlat;
        public readonly float MoveSpeed;
        public readonly float CaptureSpeed;
        public readonly int ThreatValue;

        public SkillDebugUnitState(UnitLogic unit)
        {
            InstanceId = unit.GetInstanceID();
            DisplayLabel = FormatSkillDebugUnit(unit);
            Alive = unit.IsAlive;
            Summoned = unit.IsSummoned;
            Stunned = unit.IsStunned;
            ControlImmune = unit.IsControlImmune;
            FixedCharging = unit.IsFixedCharging;
            StunRemainingSeconds = unit.StunRemainingSeconds;
            ControlImmunityRemainingSeconds = unit.ControlImmunityRemainingSeconds;
            Shield = unit.TemporaryShield;
            MaxHp = unit.maxHp;
            CurrentHp = unit.currentHp;
            Armor = unit.armor;
            BayonetArmor = unit.bayonetArmor;
            CritRate = unit.critRate;
            CritDamage = unit.critDamage;
            FireDamage = unit.fireDamage;
            FireRate = unit.fireRate;
            FireSpeed = unit.fireSpeed;
            FireRange = unit.fireRange;
            MaxAmmo = unit.maxAmmo;
            CurrentAmmo = unit.currentAmmo;
            AmmoSpeed = unit.ammoSpeed;
            FirePenPct = unit.firePenPct;
            FirePenFlat = unit.firePenFlat;
            DamageAoe = unit.damageAoe;
            BayonetDamage = unit.bayonetDamage;
            BayonetSpeed = unit.bayonetSpeed;
            BayonetRange = unit.bayonetRange;
            BayonetPenPct = unit.bayonetPenPct;
            BayonetPenFlat = unit.bayonetPenFlat;
            MoveSpeed = unit.moveSpeed;
            CaptureSpeed = unit.captureSpeed;
            ThreatValue = unit.threatValue;
        }

        public bool TryGetStat(string statName, out float value)
        {
            switch (NormalizeKey(statName))
            {
                case "shield": value = Shield; return true;
                case "basehp":
                case "maxhp":
                case "hp": value = MaxHp; return true;
                case "currenthp":
                case "health": value = CurrentHp; return true;
                case "armor": value = Armor; return true;
                case "bayonetarmor": value = BayonetArmor; return true;
                case "critrate": value = CritRate; return true;
                case "critdamage": value = CritDamage; return true;
                case "damage":
                case "firedamage": value = FireDamage; return true;
                case "firerate": value = FireRate; return true;
                case "attackspeed":
                case "firespeed": value = FireSpeed; return true;
                case "attackrange":
                case "firerange": value = FireRange; return true;
                case "maxammo":
                case "ammo": value = MaxAmmo; return true;
                case "currentammo": value = CurrentAmmo; return true;
                case "ammospeed": value = AmmoSpeed; return true;
                case "firepenpct": value = FirePenPct; return true;
                case "firepenflat": value = FirePenFlat; return true;
                case "damageaoe": value = DamageAoe; return true;
                case "bayonetdamage": value = BayonetDamage; return true;
                case "bayonetspeed": value = BayonetSpeed; return true;
                case "bayonetrange": value = BayonetRange; return true;
                case "bayonetpenpct": value = BayonetPenPct; return true;
                case "bayonetpenflat": value = BayonetPenFlat; return true;
                case "movespeed": value = MoveSpeed; return true;
                case "capturespeed": value = CaptureSpeed; return true;
                case "threatvalue": value = ThreatValue; return true;
                default: value = 0f; return false;
            }
        }
    }

    private sealed class SkillDebugOutcome
    {
        public readonly bool Applied;
        public readonly SkillDefinition Skill;
        public readonly string Detail;

        public SkillDebugOutcome(bool applied, SkillDefinition skill, string detail)
        {
            Applied = applied;
            Skill = skill;
            Detail = string.IsNullOrWhiteSpace(detail) ? "没有详细结果" : detail;
        }
    }

    private sealed class SkillDebugTrace
    {
        public readonly SkillTriggerBranch Branch;
        public readonly UnitLogic Source;
        public readonly UnitLogic EventTarget;
        public readonly TraitSkillRuntime TraitRuntime;
        public readonly float BattleSeconds;
        public readonly string CauseLabel;
        public readonly List<SkillDebugOutcome> Outcomes = new List<SkillDebugOutcome>();
        private readonly string sourceSnapshot;

        public SkillDebugTrace(
            SkillTriggerBranch branch,
            UnitLogic source,
            UnitLogic eventTarget,
            TraitSkillRuntime traitRuntime,
            float battleSeconds,
            string causeLabel)
        {
            Branch = branch;
            Source = source;
            EventTarget = eventTarget;
            TraitRuntime = traitRuntime;
            BattleSeconds = battleSeconds;
            CauseLabel = causeLabel ?? string.Empty;
            sourceSnapshot = BuildSourceLabel();
        }

        public void AddOutcome(bool applied, SkillDefinition skill, string detail)
        {
            Outcomes.Add(new SkillDebugOutcome(applied, skill, detail));
        }

        public string BuildSourceLabel()
        {
            if (TraitRuntime != null)
            {
                ActiveTraitTierModel activeTier = TraitRuntime.ActiveTier;
                TraitSO trait = activeTier != null ? activeTier.Trait : null;
                string traitName = trait != null && !string.IsNullOrWhiteSpace(trait.traitName)
                    ? trait.traitName
                    : trait != null ? trait.name : "未知羁绊";
                UnitLogic factionSource = Source;
                if (factionSource == null && TraitRuntime.QualifyingUnits.Count > 0)
                {
                    factionSource = TraitRuntime.QualifyingUnits[0];
                }

                return GetFactionLabel(factionSource) + "羁绊技能 " + traitName;
            }

            return GetFactionLabel(Source) + (Source != null && Source.IsSummoned ? "召唤物技能 " : "单位技能 ") + FormatSkillDebugUnit(Source);
        }

        public string BuildSkillIdLabel()
        {
            List<string> skillIds = new List<string>();
            if (Branch != null)
            {
                for (int i = 0; i < Branch.Effects.Count; i++)
                {
                    SkillDefinition effect = Branch.Effects[i];
                    string skillId = effect != null ? effect.SkillID : string.Empty;
                    if (!string.IsNullOrWhiteSpace(skillId) && !skillIds.Contains(skillId))
                    {
                        skillIds.Add(skillId);
                    }
                }
            }

            return skillIds.Count > 0 ? string.Join(" + ", skillIds.ToArray()) : "无 SkillID";
        }

        public string BuildCauseLabel()
        {
            return sourceSnapshot + " 的 " + BuildSkillIdLabel();
        }

        private static string GetFactionLabel(UnitLogic unit)
        {
            if (unit == null)
            {
                return "[未知阵营]";
            }

            switch (unit.faction)
            {
                case UnitFaction.Player: return "[玩家]";
                case UnitFaction.Enemy: return "[敌方]";
                default: return "[中立]";
            }
        }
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

    private sealed class BounceShotCharge
    {
        public readonly SkillDefinition Skill;
        public readonly int BounceCount;
        public readonly string DamageFormula;

        public BounceShotCharge(SkillDefinition skill, int bounceCount, string damageFormula)
        {
            Skill = skill;
            BounceCount = bounceCount;
            DamageFormula = damageFormula;
        }
    }

    private sealed class MultiTargetShotCharge
    {
        public readonly SkillDefinition Skill;
        public readonly int MaxTargetCount;
        public readonly string DamagePercentageFormula;

        public MultiTargetShotCharge(SkillDefinition skill, int maxTargetCount, string damagePercentageFormula)
        {
            Skill = skill;
            MaxTargetCount = maxTargetCount;
            DamagePercentageFormula = damagePercentageFormula;
        }
    }

    private sealed class SkillConfigurationCell
    {
        public readonly string Key;
        public readonly List<SkillDefinition> Definitions;
        public readonly List<SkillTriggerBranch> Branches;

        public SkillConfigurationCell(string key, List<SkillDefinition> definitions)
        {
            Key = string.IsNullOrWhiteSpace(key) ? "SkillCell" : key;
            Definitions = definitions ?? new List<SkillDefinition>();
            Branches = BuildTriggerBranchesForCell(Key, Definitions);
        }
    }

    private sealed class SkillTriggerBranch
    {
        public readonly string Key;
        public readonly string TriggerSignature;
        public readonly int TriggerKind;
        public readonly List<SkillDefinition> Effects = new List<SkillDefinition>();

        public SkillTriggerBranch(string key, string triggerSignature, int triggerKind)
        {
            Key = key;
            TriggerSignature = triggerSignature;
            TriggerKind = triggerKind;
        }
    }

    private sealed class SkillBranchState
    {
        public int Count;
        public float ElapsedSeconds;
        public bool IsResolving;
        public SkillDebugTrace PendingDebugTrace;
        private readonly Dictionary<int, SharedRandomTargetState> sharedRandomTargetsBySource = new Dictionary<int, SharedRandomTargetState>();

        public SharedRandomTargetState GetSharedRandomTarget(UnitLogic source)
        {
            int sourceId = source != null ? source.GetInstanceID() : 0;
            if (!sharedRandomTargetsBySource.TryGetValue(sourceId, out SharedRandomTargetState state))
            {
                state = new SharedRandomTargetState();
                sharedRandomTargetsBySource[sourceId] = state;
            }

            return state;
        }

        public void ClearSharedRandomTargets()
        {
            sharedRandomTargetsBySource.Clear();
        }
    }

    private sealed class SharedRandomTargetState
    {
        public bool HasResolved;
        public UnitLogic Target;
    }

    private sealed class SkillChainExecution
    {
        public readonly SkillTriggerBranch Branch;
        public readonly List<SkillDefinition> Effects;
        public readonly SkillBranchState State;
        public readonly UnitLogic Source;
        public readonly UnitLogic EventTarget;
        public readonly float FirepowerAtCriticalHit;
        public readonly int ResolutionPhase;
        public readonly TraitSkillRuntime TraitRuntime;
        public readonly SkillDebugTrace DebugTrace;
        public int NextEffectIndex;

        public SkillChainExecution(
            SkillTriggerBranch branch,
            List<SkillDefinition> effects,
            SkillBranchState state,
            UnitLogic source,
            UnitLogic eventTarget,
            float firepowerAtCriticalHit,
            int resolutionPhase,
            TraitSkillRuntime traitRuntime,
            SkillDebugTrace debugTrace)
        {
            Branch = branch;
            Effects = effects ?? new List<SkillDefinition>();
            State = state;
            Source = source;
            EventTarget = eventTarget;
            FirepowerAtCriticalHit = firepowerAtCriticalHit;
            ResolutionPhase = resolutionPhase;
            TraitRuntime = traitRuntime;
            DebugTrace = debugTrace;
        }
    }

    private sealed class TraitSkillRuntime
    {
        public readonly ActiveTraitTierModel ActiveTier;
        public readonly List<SkillDefinition> SkillDefinitions;
        public readonly List<SkillTriggerBranch> Branches;
        public readonly List<UnitLogic> QualifyingUnits;
        private readonly Dictionary<string, float> periodicTimes = new Dictionary<string, float>();
        private readonly Dictionary<string, int> eventCounts = new Dictionary<string, int>();
        private readonly Dictionary<string, SkillBranchState> branchStates = new Dictionary<string, SkillBranchState>(StringComparer.OrdinalIgnoreCase);

        public TraitSkillRuntime(ActiveTraitTierModel activeTier, List<SkillDefinition> skillDefinitions)
        {
            ActiveTier = activeTier;
            SkillDefinitions = skillDefinitions ?? new List<SkillDefinition>();
            string cellKey = activeTier != null && activeTier.Trait != null
                ? activeTier.Trait.GetInstanceID().ToString(CultureInfo.InvariantCulture) + ":" + activeTier.UnitCount.ToString(CultureInfo.InvariantCulture)
                : "TraitCell";
            Branches = BuildTriggerBranchesForCell(cellKey, SkillDefinitions);
            QualifyingUnits = activeTier != null && activeTier.QualifyingUnits != null
                ? new List<UnitLogic>(activeTier.QualifyingUnits)
                : new List<UnitLogic>();
        }

        public SkillBranchState GetBranchState(SkillTriggerBranch branch, UnitLogic eventSource)
        {
            string branchKey = branch != null ? branch.Key : "MissingBranch";
            int sourceId = eventSource != null ? eventSource.GetInstanceID() : 0;
            string key = branchKey + ":" + sourceId.ToString(CultureInfo.InvariantCulture);
            if (!branchStates.TryGetValue(key, out SkillBranchState state))
            {
                state = new SkillBranchState();
                branchStates[key] = state;
            }

            return state;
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
        public readonly List<SkillTriggerBranch> Branches;
        private readonly Dictionary<string, int> triggerCounts = new Dictionary<string, int>();
        private readonly Dictionary<string, float> periodicTimes = new Dictionary<string, float>();
        private readonly Dictionary<string, SkillBranchState> branchStates = new Dictionary<string, SkillBranchState>(StringComparer.OrdinalIgnoreCase);

        public UnitSkillRuntime(UnitLogic owner, List<SkillDefinition> skillDefinitions)
            : this(owner, new List<SkillConfigurationCell>
            {
                new SkillConfigurationCell("LegacyUnitCell", skillDefinitions)
            })
        {
        }

        public UnitSkillRuntime(UnitLogic owner, List<SkillConfigurationCell> cells)
        {
            Owner = owner;
            SkillDefinitions = new List<SkillDefinition>();
            Branches = new List<SkillTriggerBranch>();
            if (cells == null)
            {
                return;
            }

            for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
            {
                SkillConfigurationCell cell = cells[cellIndex];
                if (cell == null)
                {
                    continue;
                }

                for (int definitionIndex = 0; definitionIndex < cell.Definitions.Count; definitionIndex++)
                {
                    SkillDefinition definition = cell.Definitions[definitionIndex];
                    if (definition != null && !SkillDefinitions.Contains(definition))
                    {
                        SkillDefinitions.Add(definition);
                    }
                }

                Branches.AddRange(cell.Branches);
            }
        }

        public SkillBranchState GetBranchState(SkillTriggerBranch branch)
        {
            string key = branch != null ? branch.Key : "MissingBranch";
            if (!branchStates.TryGetValue(key, out SkillBranchState state))
            {
                state = new SkillBranchState();
                branchStates[key] = state;
            }

            return state;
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
