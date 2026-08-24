using System;
using System.Collections.Generic;
using System.Reflection;
using System.Globalization;
using UnityEngine;
using UnityEngine.Serialization;

public enum UnitFaction
{
    Player = 0,
    Enemy = 1,
    Neutral = 2
}

public enum PlayerDirective
{
    PushLine = 0,
    Push = 0,
    Advance = 0,
    CapturePoint = 1,
    Capture = 1
}

public enum CombatModifierType
{
    IndependentAmp,
    IndependentReduction,
    FlatReduction
}

public enum DamageType
{
    Fire = 0,
    Bullet = 0,
    Ranged = 0,
    Shooting = 0,
    Bayonet = 1,
    Melee = 1
}

public enum AttackDamageTrack
{
    Fire,
    Bayonet
}

public sealed class UnitLogic : MonoBehaviour
{
    private const float TargetSearchInterval = 0.2f;
    private const float GridArrivalTolerance = 0.03f;

    private static readonly List<UnitLogic> activeUnits = new List<UnitLogic>();
    public static IReadOnlyList<UnitLogic> ActiveUnits => activeUnits;

    public static event Action<UnitLogic, UnitLogic, int, AttackDamageTrack> UnitDamaged;
    public static event Action<UnitLogic, UnitLogic, int, AttackDamageTrack> NormalAttackHitResolved;
    public static event Action<UnitLogic, UnitLogic> UnitDied;
    public static event Action<UnitLogic, UnitLogic> UnitKilled;
    public static event Action<UnitLogic, UnitLogic> FireAttackPerformed;
    public static event Action<UnitLogic, UnitLogic> BayonetAttackPerformed;
    public static event Action<UnitLogic, UnitLogic, AttackDamageTrack, float> CriticalAttackResolved;
    public static event Action<UnitLogic, UnitLogic> HostileContacted;

    private readonly List<UnitLogic> scratchMultiTargetShotTargets = new List<UnitLogic>();
    private readonly List<FireShotPlan> scratchMultiTargetShotPlans = new List<FireShotPlan>();
    private readonly List<FireShotPlan> scratchFallbackFireShotPlans = new List<FireShotPlan>();

    [Header("Static Table Data")]
    public UnitLogicDataSO unitDataConfig;

    [Header("Projectile References")]
    public GameObject bulletPrefab;
    public Transform firePoint;

    [Header("Dynamic Model")]
    public Transform modelContainer;

    [Header("Synergy References")]
    public List<TraitSO> baseTraits = new List<TraitSO>();
    public string synergyIdentityOverride;

    [FormerlySerializedAs("faction")]
    [SerializeField] private UnitFaction runtimeFaction = UnitFaction.Player;
    [FormerlySerializedAs("playerDirective")]
    [SerializeField] private PlayerDirective runtimePlayerDirective = PlayerDirective.PushLine;
    [FormerlySerializedAs("unitCost")]
    [SerializeField] private int runtimeUnitCost = 1;
    [FormerlySerializedAs("unitPrice")]
    [SerializeField] private int runtimeUnitPrice = 1;
    [FormerlySerializedAs("unitRare")]
    [SerializeField] private int runtimeUnitRare = 1;
    [FormerlySerializedAs("unitTier")]
    [SerializeField] private int runtimeUnitTier = 1;
    [FormerlySerializedAs("unitType")]
    [SerializeField] private int runtimeUnitType;
    [FormerlySerializedAs("attackType")]
    [SerializeField] private int runtimeAttackType;
    [FormerlySerializedAs("maxHp")]
    [SerializeField] private int runtimeMaxHp = 100;
    [FormerlySerializedAs("currentHp")]
    [SerializeField] private int runtimeCurrentHp = 100;
    [FormerlySerializedAs("armor")]
    [SerializeField] private int runtimeArmor;
    [FormerlySerializedAs("bayonetArmor")]
    [SerializeField] private int runtimeBayonetArmor;
    [FormerlySerializedAs("critRate")]
    [SerializeField] private float runtimeCritRate;
    [FormerlySerializedAs("critDamage")]
    [SerializeField] private float runtimeCritDamage = 1.5f;
    [FormerlySerializedAs("damage")]
    [FormerlySerializedAs("fireDamage")]
    [SerializeField] private int runtimeFireDamage = 10;
    [FormerlySerializedAs("fireRate")]
    [SerializeField] private float runtimeFireRate = 8f;
    [FormerlySerializedAs("attackSpeed")]
    [SerializeField] private float runtimeFireSpeed = 1f;
    [FormerlySerializedAs("attackRange")]
    [SerializeField] private int runtimeFireRange = 3;
    [FormerlySerializedAs("maxAmmo")]
    [SerializeField] private int runtimeMaxAmmo = 6;
    [FormerlySerializedAs("currentAmmo")]
    [SerializeField] private int runtimeCurrentAmmo = 6;
    [FormerlySerializedAs("ammoSpeed")]
    [SerializeField] private int runtimeAmmoSpeed = 1;
    [FormerlySerializedAs("firePenPct")]
    [SerializeField] private float runtimeFirePenPct;
    [FormerlySerializedAs("firePenFlat")]
    [SerializeField] private float runtimeFirePenFlat;
    [FormerlySerializedAs("damageAoe")]
    [SerializeField] private int runtimeDamageAoe;
    [FormerlySerializedAs("bayonetId")]
    [SerializeField] private string runtimeBayonetId;
    [FormerlySerializedAs("bayonetDamage")]
    [SerializeField] private int runtimeBayonetDamage = 8;
    [FormerlySerializedAs("bayonetCost")]
    [SerializeField] private string runtimeBayonetCost;
    [FormerlySerializedAs("bayonetSpeed")]
    [SerializeField] private float runtimeBayonetSpeed = 1f;
    [FormerlySerializedAs("bayonetRange")]
    [SerializeField] private int runtimeBayonetRange = 1;
    [FormerlySerializedAs("bayonetPenPct")]
    [SerializeField] private float runtimeBayonetPenPct;
    [FormerlySerializedAs("bayonetPenFlat")]
    [SerializeField] private float runtimeBayonetPenFlat;
    [FormerlySerializedAs("moveSpeed")]
    [SerializeField] private float runtimeMoveSpeed = 1.5f;
    [FormerlySerializedAs("captureSpeed")]
    [SerializeField] private float runtimeCaptureSpeed = 5f;
    [FormerlySerializedAs("threatValue")]
    [SerializeField] private int runtimeThreatValue = 1;

    [FormerlySerializedAs("isVeteran")]
    [SerializeField] private bool runtimeIsVeteran;
    [SerializeField] private bool isPositionLocked;
    [SerializeField] private bool isCombatEnabled = true;
    [SerializeField] private bool hasGridPosition;
    [SerializeField] private Vector2Int gridPosition;
    [SerializeField] private bool runtimeInBayonetMode;
    [SerializeField] private bool runtimeIsSummoned;
    [SerializeField] private int runtimeTemporaryShield;
    [SerializeField] private float runtimeStunRemainingSeconds;
    [SerializeField] private float runtimeControlImmunityEndTime;
    [SerializeField] private bool runtimeControlImmunityUntilBattleEnd;

    private readonly List<TemporaryShieldLayer> temporaryShieldLayers = new List<TemporaryShieldLayer>();
    private readonly Dictionary<string, float> independentAmpModifiers = new Dictionary<string, float>();
    private readonly Dictionary<string, float> independentReductionModifiers = new Dictionary<string, float>();
    private readonly Dictionary<string, float> flatReductionModifiers = new Dictionary<string, float>();
    private readonly List<string> combatModifierSkillOrder = new List<string>();
    private readonly DistanceAttackAmplifier distanceAttackAmplifier = new DistanceAttackAmplifier();

    private UnitLogic currentTarget;
    private float attackCooldown;
    private float targetSearchCooldown;
    private bool fixedChargeActive;
    private bool fixedChargeUsesBattlefieldSpace;
    private Vector3 fixedChargeDestination;
    private float fixedChargeSpeed;
    private Action<bool> fixedChargeCompleted;
    private bool runtimeValuesInitialized;
    private bool hasTriggeredBayonetContact;
    private bool commitToCurrentTargetUntilResolved;
    private bool warnedMissingFollowupProjectilePrefab;
    private int nextTemporaryShieldLayerId = 1;
    public IReadOnlyDictionary<string, float> IndependentAmpModifiers => independentAmpModifiers;
    public IReadOnlyDictionary<string, float> IndependentReductionModifiers => independentReductionModifiers;
    public IReadOnlyDictionary<string, float> FlatReductionModifiers => flatReductionModifiers;

    public bool AddOrUpdateDistanceAttackAmplifier(string skillId, float bonusPerGridPercent, float maxBonusPercent)
    {
        return distanceAttackAmplifier.AddOrUpdate(skillId, bonusPerGridPercent, maxBonusPercent);
    }

    public bool RemoveDistanceAttackAmplifier(string skillId)
    {
        return distanceAttackAmplifier.Remove(skillId);
    }

    public void ClearDistanceAttackAmplifiers()
    {
        distanceAttackAmplifier.Clear();
    }

    public UnitFaction faction
    {
        get => ShouldPreviewConfig() ? ConvertFaction(unitDataConfig.faction) : runtimeFaction;
        set => runtimeFaction = value;
    }

    public PlayerDirective playerDirective
    {
        get => ShouldPreviewConfig() ? ConvertPlayerDirective(unitDataConfig.playerDirective) : runtimePlayerDirective;
        set => runtimePlayerDirective = value;
    }

    public int unitCost
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.unitCost) : runtimeUnitCost;
        set => runtimeUnitCost = Mathf.Max(0, value);
    }

    public int unitPrice
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.unitPrice) : runtimeUnitPrice;
        set => runtimeUnitPrice = Mathf.Max(0, value);
    }

    public int unitRare
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.unitRare) : runtimeUnitRare;
        set => runtimeUnitRare = Mathf.Max(0, value);
    }

    public int unitTier
    {
        get => ShouldPreviewConfig() ? Mathf.Max(1, unitDataConfig.unitTier) : runtimeUnitTier;
        set => runtimeUnitTier = Mathf.Max(1, value);
    }

    public int unitType
    {
        get => ShouldPreviewConfig() ? unitDataConfig.unitType : runtimeUnitType;
        set => runtimeUnitType = value;
    }

    public int attackType
    {
        get => ShouldPreviewConfig() ? unitDataConfig.attackType : runtimeAttackType;
        set => runtimeAttackType = value;
    }

    public int maxHp
    {
        get => ShouldPreviewConfig() ? Mathf.Max(1, unitDataConfig.baseHp) : runtimeMaxHp;
        set => runtimeMaxHp = Mathf.Max(1, value);
    }

    public int currentHp
    {
        get => ShouldPreviewConfig() ? Mathf.Max(1, unitDataConfig.baseHp) : runtimeCurrentHp;
        set => runtimeCurrentHp = Mathf.Clamp(value, 0, Mathf.Max(1, runtimeMaxHp));
    }

    public int armor
    {
        get => ShouldPreviewConfig() ? unitDataConfig.baseArmor : runtimeArmor;
        set => runtimeArmor = value;
    }

    public int bayonetArmor
    {
        get => ShouldPreviewConfig() ? unitDataConfig.bayonetArmor : runtimeBayonetArmor;
        set => runtimeBayonetArmor = value;
    }

    public float critRate
    {
        get => ShouldPreviewConfig() ? Mathf.Clamp01(unitDataConfig.critRate) : runtimeCritRate;
        set => runtimeCritRate = Mathf.Clamp01(value);
    }

    public float critDamage
    {
        get => ShouldPreviewConfig() ? Mathf.Max(1f, unitDataConfig.critDamage) : runtimeCritDamage;
        set => runtimeCritDamage = Mathf.Max(1f, value);
    }

    public int damage
    {
        get => fireDamage;
        set => fireDamage = value;
    }

    public int fireDamage
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.fireDamage) : runtimeFireDamage;
        set
        {
            runtimeFireDamage = Mathf.Max(0, value);
        }
    }

    public float fireRate
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.fireRate) : runtimeFireRate;
        set => runtimeFireRate = Mathf.Max(0f, value);
    }

    public float attackSpeed
    {
        get => fireSpeed;
        set => fireSpeed = value;
    }

    public float fireSpeed
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0.01f, unitDataConfig.fireSpeed) : runtimeFireSpeed;
        set => runtimeFireSpeed = Mathf.Max(0.01f, value);
    }

    public int attackRange
    {
        get => fireRange;
        set => fireRange = value;
    }

    public int fireRange
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.fireRange) : runtimeFireRange;
        set => runtimeFireRange = Mathf.Max(0, value);
    }

    public int maxAmmo
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.ammo) : runtimeMaxAmmo;
        set => runtimeMaxAmmo = Mathf.Max(0, value);
    }

    public int currentAmmo
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.ammo) : runtimeCurrentAmmo;
        set
        {
            runtimeCurrentAmmo = Mathf.Clamp(value, 0, Mathf.Max(0, runtimeMaxAmmo));
            ExitBayonetModeIfAmmoRestored();
        }
    }

    public int ammo
    {
        get => maxAmmo;
        set => maxAmmo = value;
    }

    public int ammoSpeed
    {
        get => ShouldPreviewConfig() ? Mathf.Max(1, unitDataConfig.ammoSpeed) : runtimeAmmoSpeed;
        set => runtimeAmmoSpeed = Mathf.Max(1, value);
    }

    public float firePenPct
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.firePenPct) : runtimeFirePenPct;
        set => runtimeFirePenPct = Mathf.Max(0f, value);
    }

    public float firePenFlat
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.firePenFlat) : runtimeFirePenFlat;
        set => runtimeFirePenFlat = Mathf.Max(0f, value);
    }

    public int damageAoe
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.damageAoe) : runtimeDamageAoe;
        set => runtimeDamageAoe = Mathf.Max(0, value);
    }

    public string bayonetId
    {
        get => ShouldPreviewConfig() ? unitDataConfig.bayonetId : runtimeBayonetId;
        set => runtimeBayonetId = value;
    }

    public int bayonetDamage
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.bayonetDamage) : runtimeBayonetDamage;
        set => runtimeBayonetDamage = Mathf.Max(0, value);
    }

    public string bayonetCost
    {
        get => ShouldPreviewConfig() ? unitDataConfig.bayonetCost : runtimeBayonetCost;
        set => runtimeBayonetCost = value;
    }

    public float bayonetSpeed
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0.01f, unitDataConfig.bayonetSpeed) : runtimeBayonetSpeed;
        set => runtimeBayonetSpeed = Mathf.Max(0.01f, value);
    }

    public int bayonetRange
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.bayonetRange) : runtimeBayonetRange;
        set => runtimeBayonetRange = Mathf.Max(0, value);
    }

    public float bayonetPenPct
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.bayonetPenPct) : runtimeBayonetPenPct;
        set => runtimeBayonetPenPct = Mathf.Max(0f, value);
    }

    public float bayonetPenFlat
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.bayonetPenFlat) : runtimeBayonetPenFlat;
        set => runtimeBayonetPenFlat = Mathf.Max(0f, value);
    }

    public float moveSpeed
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.moveSpeed) : runtimeMoveSpeed;
        set => runtimeMoveSpeed = Mathf.Max(0f, value);
    }

    public float captureSpeed
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0f, unitDataConfig.captureSpeed) : runtimeCaptureSpeed;
        set => runtimeCaptureSpeed = Mathf.Max(0f, value);
    }

    public float CaptureSpeed => captureSpeed;

    public int threatValue
    {
        get => ShouldPreviewConfig() ? Mathf.Max(0, unitDataConfig.threatValue) : runtimeThreatValue;
        set => runtimeThreatValue = Mathf.Max(0, value);
    }

    public bool isInBayonetMode
    {
        get => runtimeInBayonetMode;
        set => runtimeInBayonetMode = value;
    }

    public int UnitPrice => unitPrice;
    public int MaxHp => maxHp;
    public int CurrentHp => currentHp;
    public int StarLevel => unitTier;
    public bool IsAlive => currentHp > 0 && gameObject.activeInHierarchy;
    public bool isVeteran
    {
        get => runtimeIsVeteran;
        set => runtimeIsVeteran = value;
    }

    public bool IsVeteran => runtimeIsVeteran;
    public bool IsPositionLocked => isPositionLocked;
    public bool IsSummoned => runtimeIsSummoned;
    public bool IsCombatEnabled => isCombatEnabled;
    public bool IsStunned => runtimeStunRemainingSeconds > 0f;
    public bool IsControlImmune => runtimeControlImmunityUntilBattleEnd || runtimeControlImmunityEndTime > Time.time;
    public bool IsFixedCharging => fixedChargeActive;
    public float StunRemainingSeconds => Mathf.Max(0f, runtimeStunRemainingSeconds);
    public float ControlImmunityRemainingSeconds => runtimeControlImmunityUntilBattleEnd
        ? -1f
        : Mathf.Max(0f, runtimeControlImmunityEndTime - Time.time);
    public bool HasGridPosition => hasGridPosition;
    public Vector2Int GridPosition => gridPosition;
    public int TemporaryShield => runtimeTemporaryShield;
    public IReadOnlyList<TraitSO> RuntimeTraits => baseTraits;

    private void Awake()
    {
        ApplyUnitDataConfig(unitDataConfig, false);
    }

    private void OnEnable()
    {
        if (!activeUnits.Contains(this))
        {
            activeUnits.Add(this);
        }

        if (!runtimeValuesInitialized)
        {
            ApplyUnitDataConfig(unitDataConfig, false);
        }
    }

    private void OnDisable()
    {
        CancelFixedCharge(false);
        activeUnits.Remove(this);
    }

    private void OnDestroy()
    {
        activeUnits.Remove(this);
    }

    private void OnValidate()
    {
        SanitizeRuntimeValues();
    }

    private void Update()
    {
        if (!CanTickCombat())
        {
            return;
        }

        TickStun(Time.deltaTime);
        if (fixedChargeActive)
        {
            TickFixedCharge(Time.deltaTime);
            return;
        }

        if (IsStunned)
        {
            return;
        }

        if (TickCommittedTarget())
        {
            return;
        }

        UnitLogic attackTarget = FindBestTargetInCurrentAttackRange();
        if (attackTarget != null)
        {
            currentTarget = attackTarget;
            TickAttack();
            return;
        }

        if (faction == UnitFaction.Player && runtimePlayerDirective == PlayerDirective.CapturePoint)
        {
            TickCapturePointDirective();
            return;
        }

        targetSearchCooldown -= Time.deltaTime;
        if (targetSearchCooldown <= 0f || currentTarget == null || !currentTarget.IsAlive)
        {
            currentTarget = FindBestTarget();
            targetSearchCooldown = TargetSearchInterval;
        }

        if (currentTarget == null)
        {
            TickDirectiveMovement();
            return;
        }

        MoveToward(currentTarget.transform.position);
    }

    public void ApplyUnitDataConfig(UnitLogicDataSO nextConfig)
    {
        ApplyUnitDataConfig(nextConfig, false);
    }

    public void InitializeFromConfig(UnitLogicDataSO config, UnitFaction initialFaction, List<TraitSO> injectedTraits)
    {
        ClearCombatModifiers();
        ClearDistanceAttackAmplifiers();
        ApplyUnitDataConfig(config, false);
        runtimeFaction = initialFaction;

        if (injectedTraits != null)
        {
            baseTraits = new List<TraitSO>(injectedTraits);
        }
        else
        {
            baseTraits = new List<TraitSO>();
        }

        runtimeCurrentHp = runtimeMaxHp;
        runtimeIsSummoned = false;
        ClearStun();
        ClearControlImmunity();
        ClearTemporaryShields();
        runtimeValuesInitialized = true;
    }

    public void ApplyUnitDataConfig(UnitLogicDataSO nextConfig, bool keepCurrentHpRatio)
    {
        float hpRatio = runtimeMaxHp > 0 ? (float)runtimeCurrentHp / runtimeMaxHp : 1f;
        unitDataConfig = nextConfig;

        if (unitDataConfig != null)
        {
            RefreshPresentationIdentity();
            runtimeFaction = ConvertFaction(unitDataConfig.faction);
            runtimePlayerDirective = ConvertPlayerDirective(unitDataConfig.playerDirective);
            runtimeUnitCost = Mathf.Max(0, unitDataConfig.unitCost);
            runtimeUnitPrice = Mathf.Max(0, unitDataConfig.unitPrice);
            runtimeUnitRare = Mathf.Max(0, unitDataConfig.unitRare);
            runtimeUnitTier = Mathf.Max(1, unitDataConfig.unitTier);
            runtimeUnitType = unitDataConfig.unitType;
            runtimeAttackType = unitDataConfig.attackType;
            runtimeMaxHp = Mathf.Max(1, unitDataConfig.baseHp);
            runtimeCurrentHp = keepCurrentHpRatio ? Mathf.Clamp(Mathf.CeilToInt(runtimeMaxHp * hpRatio), 1, runtimeMaxHp) : runtimeMaxHp;
            runtimeArmor = unitDataConfig.baseArmor;
            runtimeBayonetArmor = unitDataConfig.bayonetArmor;
            runtimeCritRate = Mathf.Clamp01(unitDataConfig.critRate);
            runtimeCritDamage = Mathf.Max(1f, unitDataConfig.critDamage);
            runtimeFireDamage = Mathf.Max(0, unitDataConfig.fireDamage);
            runtimeFireRate = Mathf.Max(0f, unitDataConfig.fireRate);
            runtimeFireSpeed = Mathf.Max(0.01f, unitDataConfig.fireSpeed);
            runtimeFireRange = Mathf.Max(0, unitDataConfig.fireRange);
            runtimeMaxAmmo = Mathf.Max(0, unitDataConfig.ammo);
            runtimeCurrentAmmo = runtimeMaxAmmo;
            runtimeAmmoSpeed = Mathf.Max(1, unitDataConfig.ammoSpeed);
            runtimeFirePenPct = Mathf.Max(0f, unitDataConfig.firePenPct);
            runtimeFirePenFlat = Mathf.Max(0f, unitDataConfig.firePenFlat);
            runtimeDamageAoe = Mathf.Max(0, unitDataConfig.damageAoe);
            runtimeBayonetId = unitDataConfig.bayonetId;
            runtimeBayonetDamage = Mathf.Max(0, unitDataConfig.bayonetDamage);
            runtimeBayonetCost = unitDataConfig.bayonetCost;
            runtimeBayonetSpeed = Mathf.Max(0.01f, unitDataConfig.bayonetSpeed);
            runtimeBayonetRange = Mathf.Max(0, unitDataConfig.bayonetRange);
            runtimeBayonetPenPct = Mathf.Max(0f, unitDataConfig.bayonetPenPct);
            runtimeBayonetPenFlat = Mathf.Max(0f, unitDataConfig.bayonetPenFlat);
            runtimeMoveSpeed = Mathf.Max(0f, unitDataConfig.moveSpeed);
            runtimeCaptureSpeed = Mathf.Max(0f, unitDataConfig.captureSpeed);
            runtimeThreatValue = Mathf.Max(0, unitDataConfig.threatValue);
        }

        SanitizeRuntimeValues();
        ApplyConfiguredBoardSprite();
        runtimeValuesInitialized = true;
        ResetCombatRuntimeOnly();
    }

    private void RefreshPresentationIdentity()
    {
        string displayName = GetDisplayName();
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            gameObject.name = displayName;
        }

        MonoBehaviour[] components = GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < components.Length; i++)
        {
            MonoBehaviour component = components[i];
            if (component == null || component == this)
            {
                continue;
            }

            TryInvokePresentationRefresh(component, "RefreshName", displayName);
            TryInvokePresentationRefresh(component, "RefreshDisplayName", displayName);
            TryInvokePresentationRefresh(component, "SetDisplayName", displayName);
            TryInvokePresentationRefresh(component, "SetName", displayName);
        }
    }

    private void TryInvokePresentationRefresh(MonoBehaviour component, string methodName, string displayName)
    {
        try
        {
            MethodInfo[] methods = component.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (!string.Equals(method.Name, methodName, StringComparison.Ordinal))
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length == 0)
                {
                    method.Invoke(component, null);
                    return;
                }

                if (parameters.Length == 1 && parameters[0].ParameterType == typeof(string))
                {
                    method.Invoke(component, new object[] { displayName });
                    return;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[UnitLogic] Failed to refresh presentation name on " + component.GetType().Name + ": " + exception.Message);
        }
    }

    public void ApplyStarUpgrade()
    {
        UnitLogicDataSO nextConfig = FindNextStarDataConfig();
        if (nextConfig != null)
        {
            ApplyUnitDataConfig(nextConfig, false);
            return;
        }

        runtimeUnitTier = Mathf.Max(1, runtimeUnitTier + 1);
        runtimeMaxHp = Mathf.Max(1, Mathf.CeilToInt(runtimeMaxHp * 1.5f));
        runtimeCurrentHp = runtimeMaxHp;
        runtimeFireDamage = Mathf.CeilToInt(runtimeFireDamage * 1.35f);
        runtimeBayonetDamage = Mathf.CeilToInt(runtimeBayonetDamage * 1.35f);
        runtimeValuesInitialized = true;

        Debug.LogWarning("[UnitLogic] Could not find next UnitLogicDataSO for " + GetDisplayName() + ". Applied a runtime fallback star upgrade instead.");
    }

    public void ResetForBattle()
    {
        ResetCombatRuntimeOnly();
        if (runtimeCurrentHp > runtimeMaxHp)
        {
            runtimeCurrentHp = runtimeMaxHp;
        }
    }

    public void SetCombatEnabled(bool enabled)
    {
        isCombatEnabled = enabled;
        if (!enabled)
        {
            CancelFixedCharge(false);
            currentTarget = null;
            attackCooldown = 0f;
            targetSearchCooldown = 0f;
            commitToCurrentTargetUntilResolved = false;
        }
    }

    public void SwitchToPushLineDirective()
    {
        runtimePlayerDirective = PlayerDirective.PushLine;
        currentTarget = null;
        commitToCurrentTargetUntilResolved = false;
    }

    public void SetFaction(UnitFaction nextFaction)
    {
        runtimeFaction = nextFaction;
    }

    public void SetVeteran(bool veteran)
    {
        runtimeIsVeteran = veteran;
    }

    public void SetSummoned(bool summoned)
    {
        runtimeIsSummoned = summoned;
    }

    public void SetPositionLocked(bool locked)
    {
        isPositionLocked = locked;
    }

    public void SetGridPosition(Vector2Int nextGridPosition)
    {
        gridPosition = nextGridPosition;
        hasGridPosition = true;
    }

    public void ClearGridPosition()
    {
        hasGridPosition = false;
        gridPosition = default;
    }

    public void SetCurrentHp(int hp)
    {
        currentHp = hp;
    }

    public void ApplyStun(float durationSeconds)
    {
        if (IsAlive && !IsControlImmune && durationSeconds > 0f)
        {
            runtimeStunRemainingSeconds = Mathf.Max(runtimeStunRemainingSeconds, durationSeconds);
        }
    }

    public void ClearStun()
    {
        runtimeStunRemainingSeconds = 0f;
    }

    public bool ApplyControlImmunity(float durationSeconds)
    {
        bool lastsUntilBattleEnd = Mathf.Approximately(durationSeconds, -1f);
        if (!IsAlive || (!lastsUntilBattleEnd && durationSeconds <= 0f))
        {
            return false;
        }

        ClearStun();
        if (lastsUntilBattleEnd)
        {
            runtimeControlImmunityUntilBattleEnd = true;
            runtimeControlImmunityEndTime = 0f;
        }
        else if (!runtimeControlImmunityUntilBattleEnd)
        {
            runtimeControlImmunityEndTime = Mathf.Max(runtimeControlImmunityEndTime, Time.time + durationSeconds);
        }

        return true;
    }

    public void ClearControlImmunity()
    {
        runtimeControlImmunityEndTime = 0f;
        runtimeControlImmunityUntilBattleEnd = false;
    }

    public bool TryBeginFixedCharge(Vector3 destinationWorldPosition, float speedInGridCellsPerSecond, Action<bool> onCompleted)
    {
        if (!CanTickCombat() || fixedChargeActive || speedInGridCellsPerSecond <= 0f)
        {
            return false;
        }

        GridManager gridManager = GridManager.Instance;
        Transform battlefield = gridManager != null ? gridManager.battlefieldContainer : null;
        fixedChargeUsesBattlefieldSpace = battlefield != null;
        fixedChargeDestination = fixedChargeUsesBattlefieldSpace
            ? battlefield.InverseTransformPoint(destinationWorldPosition)
            : destinationWorldPosition;
        fixedChargeDestination.z = fixedChargeUsesBattlefieldSpace
            ? battlefield.InverseTransformPoint(transform.position).z
            : transform.position.z;

        Vector3 currentChargePosition = fixedChargeUsesBattlefieldSpace
            ? battlefield.InverseTransformPoint(transform.position)
            : transform.position;
        if (Vector2.SqrMagnitude((Vector2)(currentChargePosition - fixedChargeDestination)) <= 0.00000001f)
        {
            onCompleted?.Invoke(true);
            return true;
        }

        fixedChargeSpeed = speedInGridCellsPerSecond;
        fixedChargeCompleted = onCompleted;
        fixedChargeActive = true;
        currentTarget = null;
        commitToCurrentTargetUntilResolved = false;
        return true;
    }

    private void TickFixedCharge(float deltaTime)
    {
        if (!fixedChargeActive)
        {
            return;
        }

        GridManager gridManager = GridManager.Instance;
        Transform battlefield = gridManager != null ? gridManager.battlefieldContainer : null;
        if (fixedChargeUsesBattlefieldSpace && battlefield == null)
        {
            CancelFixedCharge(false);
            return;
        }

        Vector3 currentPosition = fixedChargeUsesBattlefieldSpace
            ? battlefield.InverseTransformPoint(transform.position)
            : transform.position;
        Vector3 nextPosition = Vector3.MoveTowards(
            currentPosition,
            fixedChargeDestination,
            fixedChargeSpeed * Mathf.Max(0f, deltaTime));
        transform.position = fixedChargeUsesBattlefieldSpace
            ? battlefield.TransformPoint(nextPosition)
            : nextPosition;

        if (Vector2.SqrMagnitude((Vector2)(nextPosition - fixedChargeDestination)) <= 0.00000001f)
        {
            transform.position = fixedChargeUsesBattlefieldSpace
                ? battlefield.TransformPoint(fixedChargeDestination)
                : fixedChargeDestination;
            CompleteFixedCharge(true);
        }
    }

    private void CancelFixedCharge(bool reachedDestination)
    {
        if (!fixedChargeActive)
        {
            return;
        }

        CompleteFixedCharge(reachedDestination);
    }

    private void CompleteFixedCharge(bool reachedDestination)
    {
        Action<bool> callback = fixedChargeCompleted;
        fixedChargeActive = false;
        fixedChargeUsesBattlefieldSpace = false;
        fixedChargeDestination = Vector3.zero;
        fixedChargeSpeed = 0f;
        fixedChargeCompleted = null;
        callback?.Invoke(reachedDestination);
    }

    public int AddTemporaryShield(int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }

        int layerId = nextTemporaryShieldLayerId++;
        if (nextTemporaryShieldLayerId <= 0)
        {
            nextTemporaryShieldLayerId = 1;
        }

        temporaryShieldLayers.Add(new TemporaryShieldLayer(layerId, amount));
        runtimeTemporaryShield = Mathf.Max(0, runtimeTemporaryShield + amount);
        return layerId;
    }

    public void RemoveTemporaryShield(int amount)
    {
        if (amount <= 0)
        {
            return;
        }

        ConsumeTemporaryShield(amount);
    }

    public void RemoveTemporaryShieldLayer(int layerId)
    {
        if (layerId <= 0)
        {
            return;
        }

        for (int i = 0; i < temporaryShieldLayers.Count; i++)
        {
            if (temporaryShieldLayers[i].LayerId != layerId)
            {
                continue;
            }

            temporaryShieldLayers.RemoveAt(i);
            RecalculateTemporaryShield();
            return;
        }
    }

    public void ClearTemporaryShields()
    {
        temporaryShieldLayers.Clear();
        runtimeTemporaryShield = 0;
    }

    public void ReviveWithHp(int hp)
    {
        ClearStun();
        runtimeCurrentHp = Mathf.Clamp(hp, 1, runtimeMaxHp);
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        currentTarget = null;
        attackCooldown = 0f;
        targetSearchCooldown = 0f;
        commitToCurrentTargetUntilResolved = false;
        isCombatEnabled = GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentState == GameState.Battle;
    }

    public void ForceDie()
    {
        if (!IsAlive)
        {
            return;
        }

        ClearStun();
        ClearTemporaryShields();
        runtimeCurrentHp = 0;
        Die(null);
    }

    public string GetDisplayName()
    {
        if (unitDataConfig != null && !string.IsNullOrWhiteSpace(unitDataConfig.chessName))
        {
            return unitDataConfig.chessName;
        }

        return string.IsNullOrWhiteSpace(name) ? "Unit" : name.Replace("(Clone)", string.Empty).Trim();
    }

    public string GetColoredDisplayName()
    {
        string color = "#FFFFFF";
        if (faction == UnitFaction.Player)
        {
            color = "#00FFCC";
        }
        else if (faction == UnitFaction.Enemy)
        {
            color = "#FF6666";
        }

        return "<color=" + color + ">" + GetDisplayName() + "</color>";
    }

    public string GetSynergyIdentityKey()
    {
        string dataKey = GetSynergyIdentityKey(unitDataConfig);
        if (!string.IsNullOrWhiteSpace(dataKey))
        {
            return dataKey;
        }

        if (!string.IsNullOrWhiteSpace(synergyIdentityOverride))
        {
            return synergyIdentityOverride.Trim();
        }

        return GetDisplayName();
    }

    public static string GetSynergyIdentityKey(UnitLogicDataSO unitData)
    {
        if (unitData == null)
        {
            return string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(unitData.chessId))
        {
            return StripTrailingTierDigit(unitData.chessId);
        }

        if (!string.IsNullOrWhiteSpace(unitData.chessName))
        {
            return StripStarSymbols(unitData.chessName);
        }

        if (!string.IsNullOrWhiteSpace(unitData.unionId))
        {
            return unitData.unionId.Trim();
        }

        return string.Empty;
    }

    public void AddCombatModifier(CombatModifierType modifierType, string sourceKey, float value)
    {
        Dictionary<string, float> targetBook = GetModifierBook(modifierType);
        if (targetBook == null || string.IsNullOrWhiteSpace(sourceKey)
            || (modifierType == CombatModifierType.FlatReduction && value < 0f))
        {
            return;
        }

        string normalizedKey = sourceKey.Trim();
        if (!combatModifierSkillOrder.Contains(normalizedKey))
        {
            combatModifierSkillOrder.Add(normalizedKey);
        }

        targetBook.TryGetValue(normalizedKey, out float currentValue);
        targetBook[normalizedKey] = currentValue + value;
    }

    public void AddCombatModifier(string modifierType, string sourceKey, float value)
    {
        if (TryParseModifierType(modifierType, out CombatModifierType parsedType))
        {
            AddCombatModifier(parsedType, sourceKey, value);
        }
    }

    public void RemoveCombatModifier(CombatModifierType modifierType, string sourceKey)
    {
        Dictionary<string, float> targetBook = GetModifierBook(modifierType);
        if (targetBook == null || string.IsNullOrWhiteSpace(sourceKey))
        {
            return;
        }

        string normalizedKey = sourceKey.Trim();
        targetBook.Remove(normalizedKey);
        if (!independentAmpModifiers.ContainsKey(normalizedKey)
            && !independentReductionModifiers.ContainsKey(normalizedKey)
            && !flatReductionModifiers.ContainsKey(normalizedKey))
        {
            combatModifierSkillOrder.Remove(normalizedKey);
        }
    }

    public void RemoveCombatModifier(string modifierType, string sourceKey)
    {
        if (TryParseModifierType(modifierType, out CombatModifierType parsedType))
        {
            RemoveCombatModifier(parsedType, sourceKey);
        }
    }

    public void ClearCombatModifiers()
    {
        independentAmpModifiers.Clear();
        independentReductionModifiers.Clear();
        flatReductionModifiers.Clear();
        combatModifierSkillOrder.Clear();
    }

    public void ReceiveDamage(int incomingDamage)
    {
        ReceiveDamage((float)incomingDamage, 0f, 0f, AttackDamageTrack.Fire, null);
    }

    public void ReceiveDamage(float incomingDamage)
    {
        ReceiveDamage(incomingDamage, 0f, 0f, AttackDamageTrack.Fire, null);
    }

    public void ReceiveDamage(int incomingDamage, DamageType damageType)
    {
        ReceiveDamage((float)incomingDamage, 0f, 0f, ConvertDamageType(damageType), null);
    }

    public void ReceiveDamage(float incomingDamage, DamageType damageType)
    {
        ReceiveDamage(incomingDamage, 0f, 0f, ConvertDamageType(damageType), null);
    }

    public void ReceiveDamage(UnitLogic attacker, int incomingDamage, DamageType damageType)
    {
        ReceiveDamage((float)incomingDamage, 0f, 0f, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, float incomingDamage, DamageType damageType)
    {
        ReceiveDamage(incomingDamage, 0f, 0f, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, int incomingDamage, DamageType damageType, float penetrationPct)
    {
        ReceiveDamage((float)incomingDamage, penetrationPct, 0f, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, float incomingDamage, DamageType damageType, float penetrationPct)
    {
        ReceiveDamage(incomingDamage, penetrationPct, 0f, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, int incomingDamage, DamageType damageType, float penetrationPct, float penetrationFlat)
    {
        ReceiveDamage((float)incomingDamage, penetrationPct, penetrationFlat, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, float incomingDamage, DamageType damageType, float penetrationPct, float penetrationFlat)
    {
        ReceiveDamage(incomingDamage, penetrationPct, penetrationFlat, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, int incomingDamage, float penetrationPct, float penetrationFlat, DamageType damageType)
    {
        ReceiveDamage((float)incomingDamage, penetrationPct, penetrationFlat, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, float incomingDamage, float penetrationPct, float penetrationFlat, DamageType damageType)
    {
        ReceiveDamage(incomingDamage, penetrationPct, penetrationFlat, ConvertDamageType(damageType), attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, int incomingDamage)
    {
        ReceiveDamage((float)incomingDamage, 0f, 0f, AttackDamageTrack.Fire, attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, float incomingDamage)
    {
        ReceiveDamage(incomingDamage, 0f, 0f, AttackDamageTrack.Fire, attacker);
    }

    public void ReceiveDamage(UnitLogic attacker, params object[] args)
    {
        float parsedDamage = 0f;
        float parsedPenPct = 0f;
        float parsedPenFlat = 0f;
        DamageType parsedDamageType = DamageType.Fire;
        bool foundDamage = false;

        if (args != null)
        {
            for (int i = 0; i < args.Length; i++)
            {
                object arg = args[i];
                if (arg == null)
                {
                    continue;
                }

                if (arg is DamageType damageTypeArg)
                {
                    parsedDamageType = damageTypeArg;
                    continue;
                }

                if (arg is AttackDamageTrack damageTrackArg)
                {
                    parsedDamageType = damageTrackArg == AttackDamageTrack.Bayonet ? DamageType.Bayonet : DamageType.Fire;
                    continue;
                }

                if (TryConvertFloat(arg, out float numericValue))
                {
                    if (!foundDamage)
                    {
                        parsedDamage = numericValue;
                        foundDamage = true;
                    }
                    else if (Mathf.Approximately(parsedPenPct, 0f))
                    {
                        parsedPenPct = numericValue;
                    }
                    else
                    {
                        parsedPenFlat = numericValue;
                    }
                }
            }
        }

        ReceiveDamage(parsedDamage, parsedPenPct, parsedPenFlat, ConvertDamageType(parsedDamageType), attacker);
    }

    public void ReceiveDamage(int incomingDamage, UnitLogic attacker)
    {
        ReceiveDamage((float)incomingDamage, 0f, 0f, AttackDamageTrack.Fire, attacker);
    }

    public void ReceiveDamage(float incomingDamage, UnitLogic attacker)
    {
        ReceiveDamage(incomingDamage, 0f, 0f, AttackDamageTrack.Fire, attacker);
    }

    public void ReceiveDamage(int incomingDamage, float penetrationPct, float penetrationFlat)
    {
        ReceiveDamage((float)incomingDamage, penetrationPct, penetrationFlat, AttackDamageTrack.Fire, null);
    }

    public void ReceiveDamage(float incomingDamage, float penetrationPct, float penetrationFlat)
    {
        ReceiveDamage(incomingDamage, penetrationPct, penetrationFlat, AttackDamageTrack.Fire, null);
    }

    public void ReceiveDamage(float incomingDamage, float penetrationPct, float penetrationFlat, DamageType damageType)
    {
        ReceiveDamage(incomingDamage, penetrationPct, penetrationFlat, ConvertDamageType(damageType), null);
    }

    public int ReceiveDamage(float incomingDamage, float penetrationPct, float penetrationFlat, AttackDamageTrack damageTrack, UnitLogic attacker, bool isNormalAttackHit = false)
    {
        if (currentHp <= 0)
        {
            return 0;
        }

        int targetArmor = damageTrack == AttackDamageTrack.Bayonet ? bayonetArmor : armor;
        float armorFloor = GetBattleBaseArmorFloor(damageTrack);
        int finalDamage = CalculateFinalDamage(incomingDamage, targetArmor, armorFloor, penetrationPct, penetrationFlat, false, attacker);
        DamageApplicationResult applied = ApplyDamageToShieldAndHealth(finalDamage);
        if (applied.HealthDamage > 0)
        {
            currentHp -= applied.HealthDamage;
        }

        if (isNormalAttackHit && currentHp > 0)
        {
            NormalAttackHitResolved?.Invoke(this, attacker, applied.ActualDamage, damageTrack);
        }
        else if (applied.ActualDamage > 0)
        {
            UnitDamaged?.Invoke(this, attacker, applied.ActualDamage, damageTrack);
        }

        if (currentHp <= 0)
        {
            Die(attacker);
        }

        return applied.ActualDamage;
    }

    public int ReceiveTrueDamage(float incomingDamage, AttackDamageTrack damageTrack, UnitLogic attacker)
    {
        if (currentHp <= 0)
        {
            return 0;
        }

        int finalDamage = CalculateFinalDamage(incomingDamage, 0, 0f, 0f, 0f, true, attacker);
        DamageApplicationResult applied = ApplyDamageToShieldAndHealth(finalDamage);
        if (applied.HealthDamage > 0)
        {
            currentHp -= applied.HealthDamage;
        }

        if (applied.ActualDamage > 0)
        {
            UnitDamaged?.Invoke(this, attacker, applied.ActualDamage, damageTrack);
        }

        if (currentHp <= 0)
        {
            Die(attacker);
        }

        return applied.ActualDamage;
    }

    public int LoseHealthDirectly(float amount)
    {
        if (currentHp <= 0 || amount <= 0f)
        {
            return 0;
        }

        int requested = Mathf.Max(0, Mathf.CeilToInt(amount));
        int lost = Mathf.Min(currentHp, requested);
        runtimeCurrentHp -= lost;
        if (runtimeCurrentHp <= 0)
        {
            Die(null);
        }

        return lost;
    }

    private DamageApplicationResult ApplyDamageToShieldAndHealth(int incomingDamage)
    {
        int remainingDamage = Mathf.Max(0, incomingDamage);
        if (remainingDamage <= 0)
        {
            return default;
        }

        int shieldBefore = runtimeTemporaryShield;
        if (shieldBefore > 0)
        {
            remainingDamage = ConsumeTemporaryShield(remainingDamage);
        }

        int shieldDamage = Mathf.Max(0, shieldBefore - runtimeTemporaryShield);
        int healthDamage = Mathf.Min(Mathf.Max(0, currentHp), remainingDamage);
        return new DamageApplicationResult(shieldDamage, healthDamage);
    }

    private int ConsumeTemporaryShield(int incomingDamage)
    {
        int remainingDamage = Mathf.Max(0, incomingDamage);
        for (int i = 0; i < temporaryShieldLayers.Count && remainingDamage > 0;)
        {
            TemporaryShieldLayer layer = temporaryShieldLayers[i];
            int absorbedDamage = Mathf.Min(layer.RemainingAmount, remainingDamage);
            layer.RemainingAmount -= absorbedDamage;
            remainingDamage -= absorbedDamage;
            runtimeTemporaryShield = Mathf.Max(0, runtimeTemporaryShield - absorbedDamage);

            if (layer.RemainingAmount <= 0)
            {
                temporaryShieldLayers.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }

        return remainingDamage;
    }

    private void RecalculateTemporaryShield()
    {
        int total = 0;
        for (int i = 0; i < temporaryShieldLayers.Count; i++)
        {
            total += Mathf.Max(0, temporaryShieldLayers[i].RemainingAmount);
        }

        runtimeTemporaryShield = Mathf.Max(0, total);
    }

    private int CalculateFinalDamage(
        float incomingDamage,
        int targetArmor,
        float armorFloor,
        float penetrationPct,
        float penetrationFlat,
        bool ignoreArmor,
        UnitLogic attacker)
    {
        float baseDamage = Mathf.Max(0f, incomingDamage);
        if (baseDamage <= 0f)
        {
            return 0;
        }

        float effectiveArmor = ignoreArmor
            ? 0f
            : CombatRuleCalculator.ResolveEffectiveArmor(targetArmor, penetrationPct, penetrationFlat, armorFloor);
        float armorResistanceRatio = ignoreArmor ? 1f : CombatRuleCalculator.ResolveArmorMultiplier(effectiveArmor);
        float armorAdjustedDamage = baseDamage * armorResistanceRatio;
        List<CombatDamageSkill> skills = BuildDamageSkills(attacker);
        int roundedFinalDamage = CombatRuleCalculator.ResolveDamage(armorAdjustedDamage, skills);
        bool triggeredMinimumDamage = roundedFinalDamage == 1 && armorAdjustedDamage < 1f;
        string highlightColor = triggeredMinimumDamage ? "#FF9900" : "#00FFCC";

        Debug.Log(
            $"<color={highlightColor}><b>[Damage Debug] {(triggeredMinimumDamage ? "Minimum Damage Floor Triggered" : "Normal Damage")}</b></color>\n" +
            $"<b>Input</b>\n" +
            $"  incomingDamage: {incomingDamage:F2}\n" +
            $"<b>Armor / Penetration</b>\n" +
            $"  targetArmor: {targetArmor}\n" +
            $"  penetrationPct: {penetrationPct:F2}\n" +
            $"  penetrationFlat: {penetrationFlat:F2}\n" +
            $"<b>Step 1 - Armor Reduction</b>\n" +
            $"  effectiveArmor: {effectiveArmor:F2}\n" +
            $"  100 / (100 + effectiveArmor): {armorResistanceRatio:F4}\n" +
            $"  armorAdjustedDamage: {armorAdjustedDamage:F2}\n" +
            $"<b>Step 2 - Ordered Skill Modifiers</b>\n" +
            $"  skillBoundaries: {skills.Count}\n" +
            $"<color={highlightColor}><b>Final Output</b>\n" +
            $"  damage: {roundedFinalDamage}</color>");

        return roundedFinalDamage;
    }

    private AttackDamageTrack ConvertDamageType(DamageType damageType)
    {
        return damageType == DamageType.Bayonet || damageType == DamageType.Melee
            ? AttackDamageTrack.Bayonet
            : AttackDamageTrack.Fire;
    }

    private bool CanTickCombat()
    {
        if (!isCombatEnabled || !IsAlive)
        {
            return false;
        }

        return GameFlowManager.Instance == null || GameFlowManager.Instance.CurrentState == GameState.Battle;
    }

    private void TickStun(float deltaTime)
    {
        if (runtimeStunRemainingSeconds > 0f)
        {
            runtimeStunRemainingSeconds = Mathf.Max(0f, runtimeStunRemainingSeconds - deltaTime);
        }
    }

    private void TickAttack()
    {
        attackCooldown -= Time.deltaTime;
        if (attackCooldown > 0f)
        {
            return;
        }

        if (runtimeInBayonetMode)
        {
            UnitLogic bayonetTarget = currentTarget;
            bool canPerformBayonetAttack = bayonetTarget != null && bayonetTarget.IsAlive;
            PerformBayonetAttack(bayonetTarget);
            if (canPerformBayonetAttack)
            {
                BayonetAttackPerformed?.Invoke(this, bayonetTarget);
            }

            attackCooldown = GetAttackInterval(bayonetSpeed);
            return;
        }

        if (runtimeCurrentAmmo <= 0)
        {
            EnterBayonetMode();
            return;
        }

        UnitLogic fireTarget = currentTarget;
        bool canPerformFireAttack = fireTarget != null && fireTarget.IsAlive;
        PerformFireAttack(fireTarget);
        if (canPerformFireAttack)
        {
            FireAttackPerformed?.Invoke(this, fireTarget);
        }

        runtimeCurrentAmmo -= Mathf.Max(1, runtimeAmmoSpeed);
        if (runtimeCurrentAmmo <= 0)
        {
            runtimeCurrentAmmo = 0;
            EnterBayonetMode();
        }

        attackCooldown = GetAttackInterval(fireRate);
    }

    private void PerformFireAttack(UnitLogic target)
    {
        if (target == null || !target.IsAlive)
        {
            return;
        }

        SkillRuntimeManager skillRuntime = SkillRuntimeManager.Instance;
        int maxTargetCount = 1;
        float firepowerPercentage = 100f;
        if (skillRuntime != null)
        {
            skillRuntime.TryConsumeMultiTargetShot(this, out maxTargetCount, out firepowerPercentage);
        }

        CollectMultiTargetShotTargets(target, maxTargetCount, scratchMultiTargetShotTargets);

        int bounceCount = 0;
        float bounceDamage = 0f;
        bool hasBounceShot = skillRuntime != null
            && skillRuntime.TryConsumeBounceShot(this, out bounceCount, out bounceDamage);
        float damageRatio = firepowerPercentage * 0.01f;
        float firepowerAtShot = fireDamage;
        scratchMultiTargetShotPlans.Clear();
        for (int i = 0; i < scratchMultiTargetShotTargets.Count; i++)
        {
            UnitLogic shotTarget = scratchMultiTargetShotTargets[i];
            if (shotTarget == null || !shotTarget.IsAlive)
            {
                continue;
            }

            DistanceAttackSnapshot distanceSnapshot = CaptureDistanceAttackSnapshot(shotTarget);
            float outgoingDamage = firepowerAtShot * damageRatio * distanceSnapshot.DamageMultiplier;
            BounceProjectileContext bounceContext = hasBounceShot
                ? new BounceProjectileContext(bounceCount, bounceDamage, shotTarget)
                : null;
            scratchMultiTargetShotPlans.Add(new FireShotPlan(
                shotTarget,
                outgoingDamage,
                distanceSnapshot,
                bounceContext));
        }

        scratchFallbackFireShotPlans.Clear();
        for (int i = 0; i < scratchMultiTargetShotPlans.Count; i++)
        {
            FireShotPlan shotPlan = scratchMultiTargetShotPlans[i];
            if (shotPlan.Target == null || !shotPlan.Target.IsAlive)
            {
                continue;
            }

            bool projectileLaunched = false;
            if (bulletPrefab != null)
            {
                projectileLaunched = SpawnProjectileVisual(
                    shotPlan.Target,
                    shotPlan.OutgoingDamage,
                    AttackDamageTrack.Fire,
                    true,
                    shotPlan.DistanceSnapshot,
                    shotPlan.BounceContext);
            }

            if (!projectileLaunched)
            {
                ResolveNormalAttackHit(
                    shotPlan.Target,
                    shotPlan.OutgoingDamage,
                    firePenPct,
                    firePenFlat,
                    AttackDamageTrack.Fire,
                    shotPlan.DistanceSnapshot);
                scratchFallbackFireShotPlans.Add(shotPlan);
            }
        }

        for (int i = 0; i < scratchFallbackFireShotPlans.Count; i++)
        {
            FireShotPlan shotPlan = scratchFallbackFireShotPlans[i];
            TryLaunchBounceProjectile(shotPlan.Target, shotPlan.BounceContext);
        }
    }

    private void PerformBayonetAttack(UnitLogic target)
    {
        if (target == null || !target.IsAlive)
        {
            return;
        }

        DistanceAttackSnapshot distanceSnapshot = CaptureDistanceAttackSnapshot(target);
        float outgoingDamage = bayonetDamage * distanceSnapshot.DamageMultiplier;
        ResolveNormalAttackHit(target, outgoingDamage, bayonetPenPct, bayonetPenFlat, AttackDamageTrack.Bayonet, distanceSnapshot);
        int backlashDamage = ApplyBayonetBacklash();
        if (backlashDamage > 0)
        {
            Debug.LogWarning("[白刃战触发] " + GetDisplayName() + " 发动了白刃攻击！反噬真实伤害: " + backlashDamage);
        }
    }

    private int ApplyBayonetBacklash()
    {
        if (string.IsNullOrWhiteSpace(runtimeBayonetCost))
        {
            return 0;
        }

        string cleanedCost = runtimeBayonetCost.Trim().TrimStart('[').TrimEnd(']');
        string[] parts = cleanedCost.Split(',');
        if (parts.Length < 2)
        {
            return 0;
        }

        if (!float.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float flatDamage))
        {
            flatDamage = 0f;
        }

        if (!float.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float percentDamage))
        {
            percentDamage = 0f;
        }

        float finalBacklashDamage = flatDamage + runtimeMaxHp * percentDamage;
        if (finalBacklashDamage <= 0f)
        {
            return 0;
        }

        return LoseHealthDirectly(finalBacklashDamage);
    }

    public bool TryLaunchFollowupProjectile(UnitLogic originalTarget, float firepowerPercentage, float firepowerAtTrigger = -1f)
    {
        if (firepowerPercentage <= 0f)
        {
            return false;
        }

        UnitLogic target = originalTarget;
        if (target == null)
        {
            return false;
        }

        if (bulletPrefab == null)
        {
            if (!warnedMissingFollowupProjectilePrefab)
            {
                warnedMissingFollowupProjectilePrefab = true;
                Debug.LogWarning("[UnitLogic] " + GetDisplayName() + " cannot launch a follow-up projectile because bulletPrefab is missing.");
            }

            return false;
        }

        float firepower = firepowerAtTrigger >= 0f ? firepowerAtTrigger : fireDamage;
        DistanceAttackSnapshot distanceSnapshot = CaptureDistanceAttackSnapshot(target);
        float outgoingDamage = firepower * (firepowerPercentage * 0.01f) * distanceSnapshot.DamageMultiplier;
        return SpawnProjectileVisual(target, outgoingDamage, AttackDamageTrack.Fire, false, distanceSnapshot);
    }

    internal void ResolveProjectileHit(UnitLogic target, ProjectileLaunchContext context)
    {
        if (target == null || context == null || !target.IsAlive)
        {
            return;
        }

        if (context.canCrit)
        {
            ResolveNormalAttackHit(target, context.damage, context.penetrationPct, context.penetrationFlat, context.damageTrack, context.distanceSnapshot);
        }
        else
        {
            int finalDamage = target.ReceiveDamage(context.damage, context.penetrationPct, context.penetrationFlat, context.damageTrack, this, true);
            LogDistanceAttackSnapshot(context.distanceSnapshot, target, finalDamage);
        }

        TryLaunchBounceProjectile(target, context.bounceContext);
    }

    private void ResolveNormalAttackHit(UnitLogic target, float baseDamage, float penetrationPct, float penetrationFlat, AttackDamageTrack damageTrack, DistanceAttackSnapshot distanceSnapshot)
    {
        if (target == null || !target.IsAlive)
        {
            return;
        }

        float firepowerAtCriticalHit = fireDamage;
        bool isCritical;
        float outgoingDamage = RollCriticalDamage(baseDamage, out isCritical);
        int finalDamage = target.ReceiveDamage(outgoingDamage, penetrationPct, penetrationFlat, damageTrack, this, true);
        LogDistanceAttackSnapshot(distanceSnapshot, target, finalDamage);
        if (isCritical)
        {
            CriticalAttackResolved?.Invoke(this, target, damageTrack, firepowerAtCriticalHit);
        }
    }

    private void TryLaunchBounceProjectile(UnitLogic currentTarget, BounceProjectileContext bounceContext)
    {
        if (currentTarget == null || bounceContext == null || bounceContext.RemainingBounces <= 0)
        {
            return;
        }

        UnitLogic nextTarget = FindBounceTarget(currentTarget, bounceContext.HitTargets);
        if (nextTarget == null)
        {
            return;
        }

        bounceContext.RemainingBounces--;
        bounceContext.HitTargets.Add(nextTarget);
        DistanceAttackSnapshot bounceSnapshot = new DistanceAttackSnapshot(0f, 1f);
        if (bulletPrefab != null)
        {
            SpawnProjectileVisual(nextTarget, bounceContext.BounceDamage, AttackDamageTrack.Fire, true, bounceSnapshot, bounceContext);
            return;
        }

        ResolveNormalAttackHit(nextTarget, bounceContext.BounceDamage, firePenPct, firePenFlat, AttackDamageTrack.Fire, bounceSnapshot);
        TryLaunchBounceProjectile(nextTarget, bounceContext);
    }

    private UnitLogic FindBounceTarget(UnitLogic currentTarget, List<UnitLogic> hitTargets)
    {
        UnitLogic nearestNewTarget = null;
        float nearestNewDistance = float.MaxValue;
        UnitLogic nearestRepeatedTarget = null;
        float nearestRepeatedDistance = float.MaxValue;
        IReadOnlyList<UnitLogic> units = ActiveUnits;
        for (int i = 0; i < units.Count; i++)
        {
            UnitLogic candidate = units[i];
            if (candidate == null
                || candidate == this
                || candidate == currentTarget
                || !candidate.IsAlive
                || !IsHostileTo(candidate))
            {
                continue;
            }

            float distance = Vector2.Distance(currentTarget.transform.position, candidate.transform.position);
            bool wasHit = hitTargets != null && hitTargets.Contains(candidate);
            if (!wasHit && distance < nearestNewDistance)
            {
                nearestNewTarget = candidate;
                nearestNewDistance = distance;
            }
            else if (wasHit && distance < nearestRepeatedDistance)
            {
                nearestRepeatedTarget = candidate;
                nearestRepeatedDistance = distance;
            }
        }

        return nearestNewTarget != null ? nearestNewTarget : nearestRepeatedTarget;
    }

    private bool SpawnProjectileVisual(UnitLogic target, float outgoingDamage, AttackDamageTrack damageTrack, bool canCrit, DistanceAttackSnapshot distanceSnapshot, BounceProjectileContext bounceContext = null)
    {
        Vector3 spawnPosition = firePoint != null ? firePoint.position : transform.position;
        GameObject projectileObject = Instantiate(bulletPrefab, spawnPosition, Quaternion.identity);
        ProjectileLaunchContext context = new ProjectileLaunchContext(this, target, outgoingDamage, fireSpeed, firePenPct, firePenFlat, damageTrack, canCrit, distanceSnapshot, bounceContext);
        return TryInvokeProjectileMethod(projectileObject, "Initialize", context)
            || TryInvokeProjectileMethod(projectileObject, "Setup", context)
            || TryInvokeProjectileMethod(projectileObject, "Launch", context);
    }

    private DistanceAttackSnapshot CaptureDistanceAttackSnapshot(UnitLogic target)
    {
        if (target == null)
        {
            return default;
        }

        Vector3 sourcePosition = transform.position;
        Vector3 targetPosition = target.transform.position;
        GridManager gridManager = GridManager.Instance;
        if (gridManager != null && gridManager.battlefieldContainer != null)
        {
            sourcePosition = gridManager.battlefieldContainer.InverseTransformPoint(sourcePosition);
            targetPosition = gridManager.battlefieldContainer.InverseTransformPoint(targetPosition);
        }

        float distanceInGridCells = Vector2.Distance(sourcePosition, targetPosition);
        float damageMultiplier = distanceAttackAmplifier.GetDamageMultiplier(distanceInGridCells);
        return new DistanceAttackSnapshot(distanceInGridCells, damageMultiplier);
    }

    private void LogDistanceAttackSnapshot(DistanceAttackSnapshot snapshot, UnitLogic target, int finalDamage)
    {
        if (!snapshot.HasBonus || target == null)
        {
            return;
        }

        CombatLogManager.LogRaw(
            "<color=#FFD166>【距离增伤】</color>"
            + GetColoredDisplayName()
            + " 对 "
            + target.GetColoredDisplayName()
            + " 的攻击距离 "
            + snapshot.DistanceInGridCells.ToString("F2", CultureInfo.InvariantCulture)
            + " 格，增伤 +"
            + snapshot.BonusPercent.ToString("F1", CultureInfo.InvariantCulture)
            + "% ，最终造成 "
            + finalDamage
            + " 点伤害。");
    }

    private bool TryInvokeProjectileMethod(GameObject projectileObject, string methodName, ProjectileLaunchContext context)
    {
        if (projectileObject == null || context == null)
        {
            return false;
        }

        MonoBehaviour[] behaviours = projectileObject.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour behaviour = behaviours[i];
            if (behaviour == null)
            {
                continue;
            }

            System.Reflection.MethodInfo[] methods = behaviour.GetType().GetMethods(
                System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic);

            for (int methodIndex = 0; methodIndex < methods.Length; methodIndex++)
            {
                System.Reflection.MethodInfo method = methods[methodIndex];
                if (!string.Equals(method.Name, methodName, StringComparison.Ordinal))
                {
                    continue;
                }

                object[] arguments = BuildProjectileArguments(method.GetParameters(), context);
                if (arguments == null)
                {
                    continue;
                }

                try
                {
                    method.Invoke(behaviour, arguments);
                    return true;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[UnitLogic] Projectile " + methodName + " failed on " + behaviour.GetType().Name + ": " + ex.Message);
                    return false;
                }
            }
        }

        return false;
    }

    private object[] BuildProjectileArguments(System.Reflection.ParameterInfo[] parameters, ProjectileLaunchContext context)
    {
        if (parameters == null)
        {
            return null;
        }

        object[] arguments = new object[parameters.Length];
        int unitLogicIndex = 0;
        int numericIndex = 0;

        for (int i = 0; i < parameters.Length; i++)
        {
            Type parameterType = parameters[i].ParameterType;
            string parameterName = parameters[i].Name != null ? parameters[i].Name.ToLowerInvariant() : string.Empty;

            if (parameterType.IsAssignableFrom(typeof(ProjectileLaunchContext)))
            {
                arguments[i] = context;
                continue;
            }

            if (parameterType == typeof(UnitLogic))
            {
                if (parameterName.Contains("target"))
                {
                    arguments[i] = context.target;
                }
                else if (parameterName.Contains("attacker") || parameterName.Contains("owner") || parameterName.Contains("source") || parameterName.Contains("shooter"))
                {
                    arguments[i] = context.attacker;
                }
                else
                {
                    arguments[i] = unitLogicIndex == 0 ? context.attacker : context.target;
                }

                unitLogicIndex++;
                continue;
            }

            if (parameterType == typeof(DamageType))
            {
                arguments[i] = context.damageTrack == AttackDamageTrack.Bayonet ? DamageType.Bayonet : DamageType.Shooting;
                continue;
            }

            if (parameterType == typeof(AttackDamageTrack))
            {
                arguments[i] = context.damageTrack;
                continue;
            }

            if (parameterType == typeof(float))
            {
                arguments[i] = GetProjectileNumericArgument(parameterName, numericIndex, context);
                numericIndex++;
                continue;
            }

            if (parameterType == typeof(int))
            {
                arguments[i] = Mathf.RoundToInt(GetProjectileNumericArgument(parameterName, numericIndex, context));
                numericIndex++;
                continue;
            }

            return null;
        }

        return arguments;
    }

    private float GetProjectileNumericArgument(string parameterName, int numericIndex, ProjectileLaunchContext context)
    {
        if (parameterName.Contains("damage") || parameterName.Contains("dmg"))
        {
            return context.damage;
        }

        if (parameterName.Contains("speed") || parameterName.Contains("rate"))
        {
            return context.projectileSpeed;
        }

        if (parameterName.Contains("pct") || parameterName.Contains("percent"))
        {
            return context.penetrationPct;
        }

        if (parameterName.Contains("flat") || parameterName.Contains("pen"))
        {
            return context.penetrationFlat;
        }

        if (numericIndex == 0)
        {
            return context.damage;
        }

        if (numericIndex == 1)
        {
            return context.projectileSpeed;
        }

        if (numericIndex == 2)
        {
            return context.penetrationPct;
        }

        return context.penetrationFlat;
    }

    private float RollCriticalDamage(float baseDamage, out bool isCritical)
    {
        isCritical = false;
        if (critRate <= 0f)
        {
            return baseDamage;
        }

        float normalizedCritRate = critRate > 1f ? critRate * 0.01f : critRate;
        if (UnityEngine.Random.value > normalizedCritRate)
        {
            return baseDamage;
        }

        isCritical = true;
        return baseDamage * Mathf.Max(1f, critDamage);
    }

    private UnitLogic FindBestTarget()
    {
        return FindBestTarget(float.MaxValue);
    }

    private UnitLogic FindBestTargetInCurrentAttackRange()
    {
        return FindBestTarget(GetCurrentAttackRange());
    }

    private void CollectMultiTargetShotTargets(UnitLogic primaryTarget, int maxTargetCount, List<UnitLogic> results)
    {
        if (results == null)
        {
            return;
        }

        results.Clear();
        if (primaryTarget == null || !primaryTarget.IsAlive)
        {
            return;
        }

        results.Add(primaryTarget);
        int targetLimit = Mathf.Max(1, maxTargetCount);
        while (results.Count < targetLimit)
        {
            UnitLogic bestTarget = null;
            float bestScore = float.MinValue;
            for (int i = 0; i < activeUnits.Count; i++)
            {
                UnitLogic candidate = activeUnits[i];
                if (candidate == null
                    || candidate == this
                    || !candidate.IsAlive
                    || !IsHostileTo(candidate)
                    || !CanTargetUnitType(candidate)
                    || results.Contains(candidate))
                {
                    continue;
                }

                float distance = Vector2.Distance(transform.position, candidate.transform.position);
                if (distance > fireRange)
                {
                    continue;
                }

                float score = GetAttackTargetPriorityScore(candidate, distance);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestTarget = candidate;
                }
            }

            if (bestTarget == null)
            {
                break;
            }

            results.Add(bestTarget);
        }
    }

    private UnitLogic FindBestTarget(float maxDistance)
    {
        UnitLogic bestTarget = null;
        float bestScore = float.MinValue;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic candidate = activeUnits[i];
            if (candidate == null || candidate == this || !candidate.IsAlive || !IsHostileTo(candidate) || !CanTargetUnitType(candidate))
            {
                continue;
            }

            float distance = Vector2.Distance(transform.position, candidate.transform.position);
            if (distance > maxDistance)
            {
                continue;
            }

            float score = GetAttackTargetPriorityScore(candidate, distance);
            if (score > bestScore)
            {
                bestScore = score;
                bestTarget = candidate;
            }
        }

        return bestTarget;
    }

    private float GetAttackTargetPriorityScore(UnitLogic candidate, float distance)
    {
        return faction == UnitFaction.Player && runtimePlayerDirective == PlayerDirective.PushLine
            ? -distance + UnityEngine.Random.Range(0f, 0.01f)
            : candidate.threatValue * 1000f - distance + UnityEngine.Random.Range(0f, 0.01f);
    }

    private float GetCurrentAttackRange()
    {
        return runtimeInBayonetMode ? bayonetRange : fireRange;
    }

    private float GetMovementAggroRange()
    {
        return Mathf.Max(fireRange, bayonetRange) + 1f;
    }

    private bool IsHostileTo(UnitLogic other)
    {
        if (other == null || faction == UnitFaction.Neutral || other.faction == UnitFaction.Neutral)
        {
            return false;
        }

        return faction != other.faction;
    }

    private bool CanTargetUnitType(UnitLogic candidate)
    {
        if (candidate == null)
        {
            return false;
        }

        if (runtimeAttackType == 1 && candidate.runtimeUnitType == 1)
        {
            return false;
        }

        if (runtimeAttackType == 2 && candidate.runtimeUnitType == 0)
        {
            return false;
        }

        return true;
    }

    private void TickCapturePointDirective()
    {
        Vector2Int captureGridPosition;
        Vector3 captureWorldPosition;
        if (TryGetNearestNeutralCapturePoint(out captureGridPosition, out captureWorldPosition)
            && Vector2.Distance(transform.position, captureWorldPosition) <= GridArrivalTolerance)
        {
            currentTarget = null;
            transform.position = captureWorldPosition;
            SetGridPosition(captureGridPosition);
            TickCaptureProgress();
            return;
        }

        UnitLogic movementTarget = currentTarget;
        if (!IsValidMovementAggroTarget(movementTarget))
        {
            movementTarget = FindBestTarget(GetMovementAggroRange());
            currentTarget = movementTarget;
            targetSearchCooldown = TargetSearchInterval;
        }

        if (movementTarget != null)
        {
            MoveToward(movementTarget.transform.position);
            return;
        }

        currentTarget = null;
        if (TryGetNearestNeutralCapturePoint(out captureGridPosition, out captureWorldPosition))
        {
            MoveToward(captureWorldPosition);
        }
    }

    private bool IsValidMovementAggroTarget(UnitLogic target)
    {
        if (target == null || !target.IsAlive || !IsHostileTo(target) || !CanTargetUnitType(target))
        {
            return false;
        }

        return Vector2.Distance(transform.position, target.transform.position) <= GetMovementAggroRange();
    }

    private bool TryGetNearestNeutralCapturePoint(out Vector2Int captureGridPosition, out Vector3 captureWorldPosition)
    {
        GridManager gridManager = GridManager.Instance;
        if (gridManager != null && gridManager.TryGetNearestNeutralCapturePoint(transform.position, out captureGridPosition))
        {
            captureWorldPosition = gridManager.GetBattlefieldWorldPosition(captureGridPosition, transform.position.z);
            return true;
        }

        captureGridPosition = BoardLayout.StrategicLineCenter;
        captureWorldPosition = new Vector3(captureGridPosition.x, captureGridPosition.y, transform.position.z);
        return BoardLayout.IsInsideBattlefield(captureGridPosition);
    }

    private void TickCaptureProgress()
    {
        if (GameFlowManager.Instance != null)
        {
            GameFlowManager.Instance.AddStrategicLineCapture(captureSpeed * Time.deltaTime);
        }
    }

    private void TickDirectiveMovement()
    {
        if (faction == UnitFaction.Player)
        {
            if (runtimePlayerDirective == PlayerDirective.CapturePoint)
            {
                TickCapturePointDirective();
                return;
            }

            UnitLogic nearestTarget = FindNearestTargetForMovement();
            if (nearestTarget != null)
            {
                MoveToward(nearestTarget.transform.position);
                return;
            }

            if (IsAtForwardBattlefieldEdge())
            {
                return;
            }

            MoveToward(transform.position + new Vector3(0f, 1f, 0f));
            return;
        }

        if (faction == UnitFaction.Enemy && IsAtForwardBattlefieldEdge())
        {
            return;
        }

        MoveToward(transform.position + new Vector3(0f, -1f, 0f));
    }

    private UnitLogic FindNearestTargetForMovement()
    {
        UnitLogic nearestTarget = null;
        float nearestDistance = float.MaxValue;
        for (int i = 0; i < activeUnits.Count; i++)
        {
            UnitLogic candidate = activeUnits[i];
            if (candidate == null || candidate == this || !candidate.IsAlive || !IsHostileTo(candidate) || !CanTargetUnitType(candidate))
            {
                continue;
            }

            float distance = Vector2.Distance(transform.position, candidate.transform.position);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestTarget = candidate;
            }
        }

        return nearestTarget;
    }

    private void MoveToward(Vector3 targetPosition)
    {
        if (moveSpeed <= 0f)
        {
            return;
        }

        transform.position = Vector3.MoveTowards(transform.position, targetPosition, moveSpeed * Time.deltaTime);
        ClampPositionToBattlefieldBounds();
    }

    private bool IsAtForwardBattlefieldEdge()
    {
        GetBattlefieldWorldBounds(out _, out _, out float minY, out float maxY);

        if (faction == UnitFaction.Player)
        {
            return transform.position.y >= maxY;
        }

        if (faction == UnitFaction.Enemy)
        {
            return transform.position.y <= minY;
        }

        return false;
    }

    private void ClampPositionToBattlefieldBounds()
    {
        GetBattlefieldWorldBounds(out float minX, out float maxX, out float minY, out float maxY);

        Vector3 clampedPosition = transform.position;
        clampedPosition.x = Mathf.Clamp(clampedPosition.x, minX, maxX);
        clampedPosition.y = Mathf.Clamp(clampedPosition.y, minY, maxY);
        transform.position = clampedPosition;
    }

    private void GetBattlefieldWorldBounds(out float minX, out float maxX, out float minY, out float maxY)
    {
        Vector3 minWorldPosition = new Vector3(0f, 0f, transform.position.z);
        Vector3 maxWorldPosition = new Vector3(
            BoardLayout.BattlefieldWidth - 1f,
            BoardLayout.BattlefieldHeight - 1f,
            transform.position.z);

        GridManager gridManager = GridManager.Instance;
        if (gridManager != null && gridManager.battlefieldContainer != null)
        {
            minWorldPosition = gridManager.GetBattlefieldWorldPosition(Vector2Int.zero, transform.position.z);
            maxWorldPosition = gridManager.GetBattlefieldWorldPosition(
                BoardLayout.BattlefieldMaxPosition,
                transform.position.z);
        }

        minX = Mathf.Min(minWorldPosition.x, maxWorldPosition.x);
        maxX = Mathf.Max(minWorldPosition.x, maxWorldPosition.x);
        minY = Mathf.Min(minWorldPosition.y, maxWorldPosition.y);
        maxY = Mathf.Max(minWorldPosition.y, maxWorldPosition.y);
    }

    private void EnterBayonetMode()
    {
        runtimeInBayonetMode = true;
        commitToCurrentTargetUntilResolved = false;
        hasTriggeredBayonetContact = false;
        attackCooldown = 0f;
    }

    private void ExitBayonetModeIfAmmoRestored()
    {
        if (!runtimeInBayonetMode || runtimeCurrentAmmo <= 0)
        {
            return;
        }

        runtimeInBayonetMode = false;
        hasTriggeredBayonetContact = false;
        attackCooldown = 0f;
        commitToCurrentTargetUntilResolved = IsValidMovementAggroTarget(currentTarget);
    }

    private bool TickCommittedTarget()
    {
        if (!commitToCurrentTargetUntilResolved)
        {
            return false;
        }

        if (!IsValidMovementAggroTarget(currentTarget))
        {
            commitToCurrentTargetUntilResolved = false;
            currentTarget = null;
            targetSearchCooldown = 0f;
            return false;
        }

        if (Vector2.Distance(transform.position, currentTarget.transform.position) <= GetCurrentAttackRange())
        {
            TickAttack();
            return true;
        }

        MoveToward(currentTarget.transform.position);
        return true;
    }

    private void ApplyConfiguredBoardSprite()
    {
        if (unitDataConfig == null)
        {
            return;
        }

        Sprite displaySprite = unitDataConfig.boardSprite != null
            ? unitDataConfig.boardSprite
            : unitDataConfig.unitSprite;
        if (displaySprite == null)
        {
            return;
        }

        SpriteRenderer unitModelSprite = GetComponentInChildren<SpriteRenderer>(true);
        if (unitModelSprite != null)
        {
            unitModelSprite.sprite = displaySprite;
        }
    }

    private void ResetCombatRuntimeOnly()
    {
        CancelFixedCharge(false);
        ClearStun();
        ClearControlImmunity();
        runtimeCurrentAmmo = runtimeMaxAmmo;
        runtimeInBayonetMode = runtimeMaxAmmo <= 0;
        attackCooldown = 0f;
        targetSearchCooldown = 0f;
        currentTarget = null;
        hasTriggeredBayonetContact = false;
        commitToCurrentTargetUntilResolved = false;
        ClearTemporaryShields();
    }

    private void Die(UnitLogic attacker)
    {
        CancelFixedCharge(false);
        ClearStun();
        ClearTemporaryShields();
        runtimeCurrentHp = 0;
        isCombatEnabled = false;
        currentTarget = null;
        commitToCurrentTargetUntilResolved = false;

        UnitDied?.Invoke(this, attacker);
        if (runtimeCurrentHp > 0)
        {
            return;
        }

        if (attacker != null && attacker != this && attacker.IsAlive)
        {
            UnitKilled?.Invoke(attacker, this);
        }

        if (faction == UnitFaction.Player)
        {
            gameObject.SetActive(false);
            return;
        }

        Destroy(gameObject);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        UnitLogic otherUnit = other != null ? other.GetComponent<UnitLogic>() : null;
        NotifyHostileContact(otherUnit);
        TryTriggerFirstBayonetStrike(otherUnit);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        NotifyHostileContact(other != null ? other.GetComponent<UnitLogic>() : null);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        ResetBayonetContactIfLeaving(other != null ? other.GetComponent<UnitLogic>() : null);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        UnitLogic otherUnit = collision != null && collision.collider != null ? collision.collider.GetComponent<UnitLogic>() : null;
        NotifyHostileContact(otherUnit);
        TryTriggerFirstBayonetStrike(otherUnit);
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        NotifyHostileContact(collision != null && collision.collider != null ? collision.collider.GetComponent<UnitLogic>() : null);
    }

    private void OnCollisionExit2D(Collision2D collision)
    {
        ResetBayonetContactIfLeaving(collision != null && collision.collider != null ? collision.collider.GetComponent<UnitLogic>() : null);
    }

    private void TryTriggerFirstBayonetStrike(UnitLogic other)
    {
        if (fixedChargeActive || IsStunned || !runtimeInBayonetMode || hasTriggeredBayonetContact || other == null || !other.IsAlive || !IsHostileTo(other))
        {
            return;
        }

        currentTarget = other;
        PerformBayonetAttack(other);
        hasTriggeredBayonetContact = true;
        attackCooldown = GetAttackInterval(bayonetSpeed);
    }

    private void ResetBayonetContactIfLeaving(UnitLogic other)
    {
        if (other != null && other == currentTarget)
        {
            hasTriggeredBayonetContact = false;
        }
    }

    private void NotifyHostileContact(UnitLogic other)
    {
        if (fixedChargeActive || !CanTickCombat() || other == null || !other.IsAlive || !IsHostileTo(other))
        {
            return;
        }

        HostileContacted?.Invoke(this, other);
    }

    private List<CombatDamageSkill> BuildDamageSkills(UnitLogic attacker)
    {
        int capacity = combatModifierSkillOrder.Count;
        if (attacker != null && attacker != this)
        {
            capacity += attacker.combatModifierSkillOrder.Count;
        }

        List<CombatDamageSkill> result = new List<CombatDamageSkill>(capacity);
        if (attacker != null && attacker != this)
        {
            attacker.AppendDamageSkills(result);
        }

        AppendDamageSkills(result);
        return result;
    }

    private void AppendDamageSkills(List<CombatDamageSkill> result)
    {
        for (int i = 0; i < combatModifierSkillOrder.Count; i++)
        {
            string skillKey = combatModifierSkillOrder[i];
            independentAmpModifiers.TryGetValue(skillKey, out float amplification);
            independentReductionModifiers.TryGetValue(skillKey, out float reduction);
            flatReductionModifiers.TryGetValue(skillKey, out float flatReduction);
            result.Add(new CombatDamageSkill(skillKey, amplification, reduction, flatReduction));
        }
    }

    private float GetBattleBaseArmorFloor(AttackDamageTrack damageTrack)
    {
        int battleBaseArmor;
        if (unitDataConfig != null)
        {
            battleBaseArmor = damageTrack == AttackDamageTrack.Bayonet
                ? unitDataConfig.bayonetArmor
                : unitDataConfig.baseArmor;
        }
        else
        {
            battleBaseArmor = damageTrack == AttackDamageTrack.Bayonet
                ? runtimeBayonetArmor
                : runtimeArmor;
        }

        return Mathf.Min(0, battleBaseArmor);
    }

    private Dictionary<string, float> GetModifierBook(CombatModifierType modifierType)
    {
        switch (modifierType)
        {
            case CombatModifierType.IndependentAmp:
                return independentAmpModifiers;
            case CombatModifierType.IndependentReduction:
                return independentReductionModifiers;
            case CombatModifierType.FlatReduction:
                return flatReductionModifiers;
            default:
                return null;
        }
    }

    private bool TryParseModifierType(string modifierType, out CombatModifierType parsedType)
    {
        parsedType = CombatModifierType.IndependentAmp;
        if (string.IsNullOrWhiteSpace(modifierType))
        {
            return false;
        }

        string key = modifierType.Trim().Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty).ToLowerInvariant();
        if (key == "amp" || key == "independentamp" || key == "independentampmodifiers")
        {
            parsedType = CombatModifierType.IndependentAmp;
            return true;
        }

        if (key == "reduction" || key == "independentreduction" || key == "independentreductionmodifiers")
        {
            parsedType = CombatModifierType.IndependentReduction;
            return true;
        }

        if (key == "flat" || key == "flatreduction" || key == "flatreductionmodifiers")
        {
            parsedType = CombatModifierType.FlatReduction;
            return true;
        }

        return Enum.TryParse(modifierType, true, out parsedType);
    }

    private bool TryConvertFloat(object value, out float result)
    {
        try
        {
            result = Convert.ToSingle(value, System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }
        catch
        {
            result = 0f;
            return false;
        }
    }

    private float GetAttackInterval(float speed)
    {
        return 1f / Mathf.Max(0.01f, speed);
    }

    private bool ShouldPreviewConfig()
    {
        return !runtimeValuesInitialized && unitDataConfig != null;
    }

    private void SanitizeRuntimeValues()
    {
        runtimeUnitCost = Mathf.Max(0, runtimeUnitCost);
        runtimeUnitPrice = Mathf.Max(0, runtimeUnitPrice);
        runtimeUnitRare = Mathf.Max(0, runtimeUnitRare);
        runtimeUnitTier = Mathf.Max(1, runtimeUnitTier);
        runtimeMaxHp = Mathf.Max(1, runtimeMaxHp);
        runtimeCurrentHp = Mathf.Clamp(runtimeCurrentHp, 0, runtimeMaxHp);
        runtimeCritRate = Mathf.Clamp01(runtimeCritRate);
        runtimeCritDamage = Mathf.Max(1f, runtimeCritDamage);
        runtimeFireDamage = Mathf.Max(0, runtimeFireDamage);
        runtimeFireRate = Mathf.Max(0f, runtimeFireRate);
        runtimeFireSpeed = Mathf.Max(0.01f, runtimeFireSpeed);
        runtimeFireRange = Mathf.Max(0, runtimeFireRange);
        runtimeMaxAmmo = Mathf.Max(0, runtimeMaxAmmo);
        runtimeCurrentAmmo = Mathf.Clamp(runtimeCurrentAmmo, 0, runtimeMaxAmmo);
        runtimeAmmoSpeed = Mathf.Max(1, runtimeAmmoSpeed);
        runtimeFirePenPct = Mathf.Max(0f, runtimeFirePenPct);
        runtimeFirePenFlat = Mathf.Max(0f, runtimeFirePenFlat);
        runtimeDamageAoe = Mathf.Max(0, runtimeDamageAoe);
        runtimeBayonetDamage = Mathf.Max(0, runtimeBayonetDamage);
        runtimeBayonetSpeed = Mathf.Max(0.01f, runtimeBayonetSpeed);
        runtimeBayonetRange = Mathf.Max(0, runtimeBayonetRange);
        runtimeBayonetPenPct = Mathf.Max(0f, runtimeBayonetPenPct);
        runtimeBayonetPenFlat = Mathf.Max(0f, runtimeBayonetPenFlat);
        runtimeMoveSpeed = Mathf.Max(0f, runtimeMoveSpeed);
        runtimeCaptureSpeed = Mathf.Max(0f, runtimeCaptureSpeed);
        runtimeThreatValue = Mathf.Max(0, runtimeThreatValue);
    }

    private UnitFaction ConvertFaction(int value)
    {
        if (Enum.IsDefined(typeof(UnitFaction), value))
        {
            return (UnitFaction)value;
        }

        return UnitFaction.Neutral;
    }

    private PlayerDirective ConvertPlayerDirective(int value)
    {
        if (value == 1)
        {
            return PlayerDirective.CapturePoint;
        }

        return PlayerDirective.PushLine;
    }

    private static string StripStarSymbols(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value.Replace("★", string.Empty).Replace("*", string.Empty).Trim();
    }

    private static string StripTrailingTierDigit(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length == 1)
        {
            return value;
        }

        char last = value[value.Length - 1];
        return char.IsDigit(last) ? value.Substring(0, value.Length - 1) : value;
    }

    private UnitLogicDataSO FindNextStarDataConfig()
    {
        if (unitDataConfig == null || string.IsNullOrWhiteSpace(unitDataConfig.chessId))
        {
            return null;
        }

        int nextTier = Mathf.Max(1, unitDataConfig.unitTier + 1);
        string nextChessId = BuildNextTierChessId(unitDataConfig.chessId, unitDataConfig.unitTier, nextTier);
        if (string.IsNullOrWhiteSpace(nextChessId))
        {
            return null;
        }

        UnitLogicDataSO resourceConfig = Resources.Load<UnitLogicDataSO>("Units/DataAssets/" + nextChessId);
        if (resourceConfig != null)
        {
            return resourceConfig;
        }

        resourceConfig = Resources.Load<UnitLogicDataSO>("Settings/Units/DataAssets/" + nextChessId);
        if (resourceConfig != null)
        {
            return resourceConfig;
        }

#if UNITY_EDITOR
        string[] guids = UnityEditor.AssetDatabase.FindAssets(nextChessId + " t:UnitLogicDataSO");
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[i]);
            UnitLogicDataSO editorConfig = UnityEditor.AssetDatabase.LoadAssetAtPath<UnitLogicDataSO>(assetPath);
            if (editorConfig != null && string.Equals(editorConfig.chessId, nextChessId, StringComparison.OrdinalIgnoreCase))
            {
                return editorConfig;
            }
        }
#endif

        return null;
    }

    private string BuildNextTierChessId(string currentChessId, int currentTier, int nextTier)
    {
        if (string.IsNullOrWhiteSpace(currentChessId))
        {
            return string.Empty;
        }

        string trimmed = currentChessId.Trim();
        string currentTierText = Mathf.Max(0, currentTier).ToString();
        if (trimmed.EndsWith(currentTierText, StringComparison.Ordinal))
        {
            return trimmed.Substring(0, trimmed.Length - currentTierText.Length) + nextTier;
        }

        char last = trimmed[trimmed.Length - 1];
        if (char.IsDigit(last))
        {
            return trimmed.Substring(0, trimmed.Length - 1) + nextTier;
        }

        return trimmed + nextTier;
    }

    private readonly struct FireShotPlan
    {
        public readonly UnitLogic Target;
        public readonly float OutgoingDamage;
        public readonly DistanceAttackSnapshot DistanceSnapshot;
        public readonly BounceProjectileContext BounceContext;

        public FireShotPlan(
            UnitLogic target,
            float outgoingDamage,
            DistanceAttackSnapshot distanceSnapshot,
            BounceProjectileContext bounceContext)
        {
            Target = target;
            OutgoingDamage = outgoingDamage;
            DistanceSnapshot = distanceSnapshot;
            BounceContext = bounceContext;
        }
    }

    [Serializable]
    public sealed class ProjectileLaunchContext
    {
        public UnitLogic attacker;
        public UnitLogic target;
        public float damage;
        public float projectileSpeed;
        public float penetrationPct;
        public float penetrationFlat;
        public AttackDamageTrack damageTrack;
        public bool canCrit;
        public DistanceAttackSnapshot distanceSnapshot;
        public BounceProjectileContext bounceContext;
        public Vector3 targetPositionAtLaunch;

        public void ResolveHit(UnitLogic hitUnit)
        {
            if (attacker != null)
            {
                attacker.ResolveProjectileHit(hitUnit, this);
            }
            else if (hitUnit != null)
            {
                hitUnit.ReceiveDamage(damage, penetrationPct, penetrationFlat, damageTrack, null);
            }
        }

        public ProjectileLaunchContext(UnitLogic attacker, UnitLogic target, float damage, float projectileSpeed, float penetrationPct, float penetrationFlat, AttackDamageTrack damageTrack, bool canCrit, DistanceAttackSnapshot distanceSnapshot, BounceProjectileContext bounceContext = null)
        {
            this.attacker = attacker;
            this.target = target;
            this.damage = damage;
            this.projectileSpeed = projectileSpeed;
            this.penetrationPct = penetrationPct;
            this.penetrationFlat = penetrationFlat;
            this.damageTrack = damageTrack;
            this.canCrit = canCrit;
            this.distanceSnapshot = distanceSnapshot;
            this.bounceContext = bounceContext;
            targetPositionAtLaunch = target != null ? target.transform.position : Vector3.zero;
        }
    }

    [Serializable]
    public sealed class BounceProjectileContext
    {
        public int RemainingBounces;
        public float BounceDamage;
        public readonly List<UnitLogic> HitTargets = new List<UnitLogic>();

        public BounceProjectileContext(int remainingBounces, float bounceDamage, UnitLogic initialTarget)
        {
            RemainingBounces = Mathf.Max(0, remainingBounces);
            BounceDamage = Mathf.Max(0f, bounceDamage);
            if (initialTarget != null)
            {
                HitTargets.Add(initialTarget);
            }
        }
    }

    [Serializable]
    public readonly struct DistanceAttackSnapshot
    {
        public readonly float DistanceInGridCells;
        public readonly float DamageMultiplier;

        public float BonusPercent => Mathf.Max(0f, (DamageMultiplier - 1f) * 100f);
        public bool HasBonus => BonusPercent > 0.0001f;

        public DistanceAttackSnapshot(float distanceInGridCells, float damageMultiplier)
        {
            DistanceInGridCells = Mathf.Max(0f, distanceInGridCells);
            DamageMultiplier = Mathf.Max(1f, damageMultiplier);
        }
    }

    private sealed class TemporaryShieldLayer
    {
        public readonly int LayerId;
        public int RemainingAmount;

        public TemporaryShieldLayer(int layerId, int amount)
        {
            LayerId = layerId;
            RemainingAmount = Mathf.Max(0, amount);
        }
    }

    private readonly struct DamageApplicationResult
    {
        public readonly int ShieldDamage;
        public readonly int HealthDamage;
        public int ActualDamage => ShieldDamage + HealthDamage;

        public DamageApplicationResult(int shieldDamage, int healthDamage)
        {
            ShieldDamage = Mathf.Max(0, shieldDamage);
            HealthDamage = Mathf.Max(0, healthDamage);
        }
    }
}
