using System;
using System.Collections.Generic;

public enum SummonTriggerAttemptKind
{
    Invalid,
    Progress,
    Spawn,
    CapReached
}

public sealed class SummonRecipe
{
    public string SkillId { get; private set; }
    public string ChessId { get; private set; }
    public int TriggersRequired { get; private set; }
    public int SpawnCount { get; private set; }
    public int MaxActiveCount { get; private set; }

    public SummonRecipe(string skillId, string chessId, int triggersRequired, int spawnCount, int maxActiveCount)
    {
        SkillId = skillId ?? string.Empty;
        ChessId = chessId ?? string.Empty;
        TriggersRequired = triggersRequired;
        SpawnCount = spawnCount;
        MaxActiveCount = maxActiveCount;
    }

    public bool TryValidate(out string error)
    {
        if (string.IsNullOrWhiteSpace(ChessId))
        {
            error = "requires a ChessId.";
            return false;
        }

        if (TriggersRequired <= 0 || SpawnCount <= 0 || MaxActiveCount <= 0)
        {
            error = "requires positive X, Y, and Z values.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class SummonTriggerAttempt
{
    public SummonTriggerAttemptKind Kind { get; private set; }
    public int TriggerProgress { get; private set; }
    public int TriggersRequired { get; private set; }
    public int RequestedSpawnCount { get; private set; }

    public SummonTriggerAttempt(SummonTriggerAttemptKind kind, int triggerProgress, int triggersRequired, int requestedSpawnCount)
    {
        Kind = kind;
        TriggerProgress = Math.Max(0, triggerProgress);
        TriggersRequired = Math.Max(0, triggersRequired);
        RequestedSpawnCount = Math.Max(0, requestedSpawnCount);
    }
}

/// <summary>
/// Keeps battle-scoped summon trigger pools and faction summon-cap contracts behind one small interface.
/// The caller owns battlefield placement; this module only decides progress and requested count.
/// </summary>
public sealed class SummonTriggerLedger
{
    private readonly Dictionary<string, int> triggerCountsByPool = new Dictionary<string, int>(StringComparer.Ordinal);
    private readonly Dictionary<string, int> maxActiveByFactionChessId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    public bool TryRegisterRecipe(string factionChessIdKey, SummonRecipe recipe, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(factionChessIdKey))
        {
            error = "requires a faction and ChessId key.";
            return false;
        }

        if (recipe == null)
        {
            error = "requires a recipe.";
            return false;
        }

        if (!recipe.TryValidate(out error))
        {
            return false;
        }

        int configuredCap;
        if (maxActiveByFactionChessId.TryGetValue(factionChessIdKey, out configuredCap)
            && configuredCap != recipe.MaxActiveCount)
        {
            error = "has conflicting MaxActiveCount values for the same faction and ChessId.";
            return false;
        }

        maxActiveByFactionChessId[factionChessIdKey] = recipe.MaxActiveCount;
        error = string.Empty;
        return true;
    }

    public SummonTriggerAttempt RecordEffectiveTrigger(string poolKey, string factionChessIdKey, SummonRecipe recipe, int activeCount)
    {
        string registrationError;
        if (string.IsNullOrWhiteSpace(poolKey)
            || !TryRegisterRecipe(factionChessIdKey, recipe, out registrationError))
        {
            return new SummonTriggerAttempt(SummonTriggerAttemptKind.Invalid, 0, recipe != null ? recipe.TriggersRequired : 0, 0);
        }

        int currentCount;
        triggerCountsByPool.TryGetValue(poolKey, out currentCount);
        currentCount++;
        if (currentCount < recipe.TriggersRequired)
        {
            triggerCountsByPool[poolKey] = currentCount;
            return new SummonTriggerAttempt(SummonTriggerAttemptKind.Progress, currentCount, recipe.TriggersRequired, 0);
        }

        // Any threshold consumes the whole group of triggers, including a full-board trigger.
        triggerCountsByPool[poolKey] = 0;
        int remainingCapacity = Math.Max(0, recipe.MaxActiveCount - Math.Max(0, activeCount));
        if (remainingCapacity <= 0)
        {
            return new SummonTriggerAttempt(SummonTriggerAttemptKind.CapReached, 0, recipe.TriggersRequired, 0);
        }

        int requestedSpawnCount = Math.Min(recipe.SpawnCount, remainingCapacity);
        return new SummonTriggerAttempt(SummonTriggerAttemptKind.Spawn, 0, recipe.TriggersRequired, requestedSpawnCount);
    }

    public void Clear()
    {
        triggerCountsByPool.Clear();
        maxActiveByFactionChessId.Clear();
    }
}
