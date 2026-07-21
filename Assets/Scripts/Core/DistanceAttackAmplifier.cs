using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stores a unit's active distance-attack skills and calculates their combined bonus.
/// Each SkillID contributes at most one capped percentage.
/// </summary>
public sealed class DistanceAttackAmplifier
{
    private readonly Dictionary<string, BonusConfig> bonusesBySkillId = new Dictionary<string, BonusConfig>(StringComparer.OrdinalIgnoreCase);

    public bool AddOrUpdate(string skillId, float bonusPerGridPercent, float maxBonusPercent)
    {
        if (string.IsNullOrWhiteSpace(skillId) || bonusPerGridPercent <= 0f || maxBonusPercent <= 0f)
        {
            return false;
        }

        bonusesBySkillId[skillId.Trim()] = new BonusConfig(bonusPerGridPercent, maxBonusPercent);
        return true;
    }

    public bool Remove(string skillId)
    {
        return !string.IsNullOrWhiteSpace(skillId) && bonusesBySkillId.Remove(skillId.Trim());
    }

    public void Clear()
    {
        bonusesBySkillId.Clear();
    }

    public float GetDamageMultiplier(float distanceInGridCells)
    {
        int wholeGridDistance = Mathf.Max(0, Mathf.FloorToInt(distanceInGridCells));
        float totalBonusPercent = 0f;
        foreach (BonusConfig config in bonusesBySkillId.Values)
        {
            totalBonusPercent += Mathf.Min(wholeGridDistance * config.BonusPerGridPercent, config.MaxBonusPercent);
        }

        return 1f + totalBonusPercent * 0.01f;
    }

    private readonly struct BonusConfig
    {
        public readonly float BonusPerGridPercent;
        public readonly float MaxBonusPercent;

        public BonusConfig(float bonusPerGridPercent, float maxBonusPercent)
        {
            BonusPerGridPercent = bonusPerGridPercent;
            MaxBonusPercent = maxBonusPercent;
        }
    }
}

public enum AttributeCalculationMode
{
    Flat,
    BasePercent,
    MultiplierPercent
}

public readonly struct CombatAttributeContribution
{
    public readonly AttributeCalculationMode Mode;
    public readonly float Value;

    public CombatAttributeContribution(AttributeCalculationMode mode, float value)
    {
        Mode = mode;
        Value = value;
    }
}

public sealed class CombatAttributeSkill
{
    public string SkillKey { get; }
    public IReadOnlyList<CombatAttributeContribution> Contributions { get; }

    public CombatAttributeSkill(string skillKey, params CombatAttributeContribution[] contributions)
    {
        SkillKey = skillKey ?? string.Empty;
        Contributions = contributions ?? Array.Empty<CombatAttributeContribution>();
    }
}

public readonly struct CombatDamageSkill
{
    public readonly string SkillKey;
    public readonly float Amplification;
    public readonly float Reduction;
    public readonly float FlatReduction;

    public CombatDamageSkill(string skillKey, float amplification, float reduction, float flatReduction)
    {
        SkillKey = skillKey ?? string.Empty;
        Amplification = amplification;
        Reduction = reduction;
        FlatReduction = flatReduction;
    }
}

/// <summary>
/// Pure combat math shared by runtime code and EditMode tests.
/// A list entry is one skill output boundary; contributions inside it keep full precision.
/// </summary>
public static class CombatRuleCalculator
{
    private const float ArmorFormulaBase = 100f;

    public static float ResolveAttribute(
        float battleBaseValue,
        IReadOnlyList<CombatAttributeSkill> skills,
        bool integerOutput,
        float minimum,
        float maximum)
    {
        float current = battleBaseValue;
        if (skills == null)
        {
            return ClampAndRound(current, integerOutput, minimum, maximum);
        }

        for (int i = 0; i < skills.Count; i++)
        {
            CombatAttributeSkill skill = skills[i];
            if (skill == null)
            {
                continue;
            }

            float flat = 0f;
            float basePercent = 0f;
            float multiplierPercent = 0f;
            IReadOnlyList<CombatAttributeContribution> contributions = skill.Contributions;
            for (int contributionIndex = 0; contributionIndex < contributions.Count; contributionIndex++)
            {
                CombatAttributeContribution contribution = contributions[contributionIndex];
                switch (contribution.Mode)
                {
                    case AttributeCalculationMode.BasePercent:
                        basePercent += contribution.Value;
                        break;
                    case AttributeCalculationMode.MultiplierPercent:
                        multiplierPercent += contribution.Value;
                        break;
                    default:
                        flat += contribution.Value;
                        break;
                }
            }

            current = (current + flat + battleBaseValue * basePercent) * (1f + multiplierPercent);
            current = ClampAndRound(current, integerOutput, minimum, maximum);
        }

        return current;
    }

    public static float ResolveArmor(
        float battleBaseArmor,
        IReadOnlyList<CombatAttributeSkill> ordinarySkills,
        float armorBreak)
    {
        float current = battleBaseArmor;
        float floor = Math.Min(0f, battleBaseArmor);
        if (ordinarySkills != null)
        {
            for (int i = 0; i < ordinarySkills.Count; i++)
            {
                CombatAttributeSkill skill = ordinarySkills[i];
                if (skill == null)
                {
                    continue;
                }

                float flat = 0f;
                float basePercent = 0f;
                float multiplierPercent = 0f;
                IReadOnlyList<CombatAttributeContribution> contributions = skill.Contributions;
                for (int contributionIndex = 0; contributionIndex < contributions.Count; contributionIndex++)
                {
                    CombatAttributeContribution contribution = contributions[contributionIndex];
                    switch (contribution.Mode)
                    {
                        case AttributeCalculationMode.BasePercent:
                            basePercent += contribution.Value;
                            break;
                        case AttributeCalculationMode.MultiplierPercent:
                            multiplierPercent += contribution.Value;
                            break;
                        default:
                            flat += contribution.Value;
                            break;
                    }
                }

                float percentageResult = current + Math.Abs(battleBaseArmor) * basePercent;
                percentageResult += Math.Abs(percentageResult) * multiplierPercent;
                current = Math.Max(floor, percentageResult + flat);
                current = RoundMidpointAwayFromZero(current);
            }
        }

        return RoundMidpointAwayFromZero(current - Math.Max(0f, armorBreak));
    }

    public static float ResolveEffectiveArmor(
        float armor,
        float penetrationPercent,
        float flatPenetration,
        float armorFloor)
    {
        float legalPercent = Math.Max(0f, penetrationPercent);
        float legalFlat = Math.Max(0f, flatPenetration);
        float effectiveFloor = Math.Min(armor, armorFloor);
        float percentageResult = armor * (1f - legalPercent);
        float penetrated = Math.Min(armor, percentageResult - legalFlat);
        return Math.Max(effectiveFloor, penetrated);
    }

    public static float ResolveArmorMultiplier(float effectiveArmor)
    {
        if (effectiveArmor >= 0f)
        {
            return ArmorFormulaBase / (ArmorFormulaBase + effectiveArmor);
        }

        return 2f - ArmorFormulaBase / (ArmorFormulaBase - effectiveArmor);
    }

    public static int ResolveDamage(float damage, IReadOnlyList<CombatDamageSkill> skills)
    {
        if (damage <= 0f)
        {
            return 0;
        }

        float current = damage;
        if (skills == null || skills.Count == 0)
        {
            return Math.Max(1, (int)Math.Ceiling(current));
        }

        for (int i = 0; i < skills.Count; i++)
        {
            CombatDamageSkill skill = skills[i];
            current *= Math.Max(0f, 1f + skill.Amplification);
            current *= Math.Max(0f, 1f - skill.Reduction);
            current -= Math.Max(0f, skill.FlatReduction);
            current = Math.Max(1f, (float)Math.Ceiling(current));
        }

        return Math.Max(1, (int)current);
    }

    public static float RoundMidpointAwayFromZero(float value)
    {
        return (float)Math.Round(value, MidpointRounding.AwayFromZero);
    }

    private static float ClampAndRound(float value, bool integerOutput, float minimum, float maximum)
    {
        float result = integerOutput ? RoundMidpointAwayFromZero(value) : value;
        result = Math.Max(minimum, result);
        return float.IsPositiveInfinity(maximum) ? result : Math.Min(maximum, result);
    }
}
