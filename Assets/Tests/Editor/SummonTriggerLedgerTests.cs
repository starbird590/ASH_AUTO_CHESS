using NUnit.Framework;

public sealed class SummonTriggerLedgerTests
{
    [Test]
    public void SharedTriggerPool_TriggersOnceWhenDifferentMembersReachTheThreshold()
    {
        SummonTriggerLedger ledger = new SummonTriggerLedger();
        SummonRecipe recipe = new SummonRecipe("S00901", "BombDrone", 3, 2, 5);

        Assert.IsTrue(ledger.TryRegisterRecipe("Player:BombDrone", recipe, out string error), error);

        SummonTriggerAttempt first = ledger.RecordEffectiveTrigger("Player:Trait:Armor:1:S00901", "Player:BombDrone", recipe, 0);
        SummonTriggerAttempt second = ledger.RecordEffectiveTrigger("Player:Trait:Armor:1:S00901", "Player:BombDrone", recipe, 0);
        SummonTriggerAttempt third = ledger.RecordEffectiveTrigger("Player:Trait:Armor:1:S00901", "Player:BombDrone", recipe, 0);

        Assert.AreEqual(SummonTriggerAttemptKind.Progress, first.Kind);
        Assert.AreEqual(1, first.TriggerProgress);
        Assert.AreEqual(SummonTriggerAttemptKind.Progress, second.Kind);
        Assert.AreEqual(2, second.TriggerProgress);
        Assert.AreEqual(SummonTriggerAttemptKind.Spawn, third.Kind);
        Assert.AreEqual(2, third.RequestedSpawnCount);
        Assert.AreEqual(0, third.TriggerProgress);
    }

    [Test]
    public void Trigger_PartiallyFillsRemainingCapAndConsumesTheNextFullTrigger()
    {
        SummonTriggerLedger ledger = new SummonTriggerLedger();
        SummonRecipe recipe = new SummonRecipe("S00901", "BombDrone", 2, 3, 5);
        Assert.IsTrue(ledger.TryRegisterRecipe("Player:BombDrone", recipe, out string error), error);

        ledger.RecordEffectiveTrigger("Player:Unit:1:S00901", "Player:BombDrone", recipe, 4);
        SummonTriggerAttempt partial = ledger.RecordEffectiveTrigger("Player:Unit:1:S00901", "Player:BombDrone", recipe, 4);
        ledger.RecordEffectiveTrigger("Player:Unit:1:S00901", "Player:BombDrone", recipe, 5);
        SummonTriggerAttempt full = ledger.RecordEffectiveTrigger("Player:Unit:1:S00901", "Player:BombDrone", recipe, 5);

        Assert.AreEqual(SummonTriggerAttemptKind.Spawn, partial.Kind);
        Assert.AreEqual(1, partial.RequestedSpawnCount);
        Assert.AreEqual(SummonTriggerAttemptKind.CapReached, full.Kind);
        Assert.AreEqual(0, full.RequestedSpawnCount);
        Assert.AreEqual(0, full.TriggerProgress);
    }

    [Test]
    public void RecipeRegistration_RejectsConflictingCapsForTheSameFactionAndChessId()
    {
        SummonTriggerLedger ledger = new SummonTriggerLedger();

        Assert.IsTrue(ledger.TryRegisterRecipe("Enemy:BombDrone", new SummonRecipe("S00901", "BombDrone", 3, 1, 5), out string firstError), firstError);
        Assert.IsFalse(ledger.TryRegisterRecipe("Enemy:BombDrone", new SummonRecipe("S00902", "BombDrone", 3, 1, 4), out string conflictError));
        StringAssert.Contains("conflicting", conflictError);
    }

    [Test]
    public void FactionCaps_AreIndependentForTheSameSummonedChessId()
    {
        SummonTriggerLedger ledger = new SummonTriggerLedger();
        SummonRecipe recipe = new SummonRecipe("S00901", "BombDrone", 1, 1, 2);

        Assert.IsTrue(ledger.TryRegisterRecipe("Player:BombDrone", recipe, out string playerError), playerError);
        Assert.IsTrue(ledger.TryRegisterRecipe("Enemy:BombDrone", recipe, out string enemyError), enemyError);

        SummonTriggerAttempt playerAttempt = ledger.RecordEffectiveTrigger("Player:Unit:1:S00901", "Player:BombDrone", recipe, 2);
        SummonTriggerAttempt enemyAttempt = ledger.RecordEffectiveTrigger("Enemy:Unit:1:S00901", "Enemy:BombDrone", recipe, 0);

        Assert.AreEqual(SummonTriggerAttemptKind.CapReached, playerAttempt.Kind);
        Assert.AreEqual(SummonTriggerAttemptKind.Spawn, enemyAttempt.Kind);
        Assert.AreEqual(1, enemyAttempt.RequestedSpawnCount);
    }
}
