using System;
using System.Collections.Generic;

public sealed class ReviveChargeLedger
{
    private readonly Dictionary<UnitLogic, Dictionary<string, int>> usesByUnit = new Dictionary<UnitLogic, Dictionary<string, int>>();
    private readonly HashSet<UnitLogic> activeDeaths = new HashSet<UnitLogic>();
    private readonly HashSet<UnitLogic> reviveClaimedForActiveDeath = new HashSet<UnitLogic>();

    public void Clear()
    {
        usesByUnit.Clear();
        activeDeaths.Clear();
        reviveClaimedForActiveDeath.Clear();
    }

    public void BeginDeath(UnitLogic unit)
    {
        if (unit == null)
        {
            return;
        }

        activeDeaths.Add(unit);
        reviveClaimedForActiveDeath.Remove(unit);
    }

    public void EndDeath(UnitLogic unit)
    {
        if (unit == null)
        {
            return;
        }

        activeDeaths.Remove(unit);
        reviveClaimedForActiveDeath.Remove(unit);
    }

    public bool TryConsume(UnitLogic unit, string skillId, int maxUses)
    {
        if (unit == null
            || string.IsNullOrWhiteSpace(skillId)
            || maxUses <= 0
            || !activeDeaths.Contains(unit)
            || reviveClaimedForActiveDeath.Contains(unit))
        {
            return false;
        }

        string normalizedSkillId = skillId.Trim();
        if (!usesByUnit.TryGetValue(unit, out Dictionary<string, int> usesBySkill))
        {
            usesBySkill = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            usesByUnit[unit] = usesBySkill;
        }

        usesBySkill.TryGetValue(normalizedSkillId, out int usedCount);
        if (usedCount >= maxUses)
        {
            return false;
        }

        usesBySkill[normalizedSkillId] = usedCount + 1;
        reviveClaimedForActiveDeath.Add(unit);
        return true;
    }
}
