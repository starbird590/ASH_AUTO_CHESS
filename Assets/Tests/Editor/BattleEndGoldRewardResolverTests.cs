using NUnit.Framework;

public sealed class BattleEndGoldRewardResolverTests
{
    [Test]
    public void Victory_CollectsUnconditionalAndVictoryRewardsFromDifferentSources()
    {
        BattleEndGoldReward[] rewards =
        {
            new BattleEndGoldReward("Unit A | Battle End", BattleEndGoldTrigger.BattleEnd, 2),
            new BattleEndGoldReward("Trait B | Victory", BattleEndGoldTrigger.Victory, 3),
            new BattleEndGoldReward("Unit C | Defeat", BattleEndGoldTrigger.Defeat, 5)
        };

        BattleRewardEntry[] entries = BattleEndGoldRewardResolver.Resolve(true, rewards);

        Assert.AreEqual(2, entries.Length);
        Assert.AreEqual("Unit A | Battle End", entries[0].Label);
        Assert.AreEqual(2, entries[0].Amount);
        Assert.AreEqual("Trait B | Victory", entries[1].Label);
        Assert.AreEqual(3, entries[1].Amount);
    }

    [Test]
    public void Defeat_CollectsUnconditionalAndDefeatRewardsOnly()
    {
        BattleEndGoldReward[] rewards =
        {
            new BattleEndGoldReward("Unit A | Battle End", BattleEndGoldTrigger.BattleEnd, 2),
            new BattleEndGoldReward("Unit B | Victory", BattleEndGoldTrigger.Victory, 3),
            new BattleEndGoldReward("Trait C | Defeat", BattleEndGoldTrigger.Defeat, 5)
        };

        BattleRewardEntry[] entries = BattleEndGoldRewardResolver.Resolve(false, rewards);

        Assert.AreEqual(2, entries.Length);
        Assert.AreEqual("Unit A | Battle End", entries[0].Label);
        Assert.AreEqual(2, entries[0].Amount);
        Assert.AreEqual("Trait C | Defeat", entries[1].Label);
        Assert.AreEqual(5, entries[1].Amount);
    }

    [Test]
    public void InvalidOrZeroAmounts_DoNotCreateRewardEntries()
    {
        BattleEndGoldReward[] rewards =
        {
            new BattleEndGoldReward("Zero", BattleEndGoldTrigger.BattleEnd, 0),
            new BattleEndGoldReward("Negative", BattleEndGoldTrigger.Victory, -2)
        };

        BattleRewardEntry[] entries = BattleEndGoldRewardResolver.Resolve(true, rewards);

        Assert.AreEqual(0, entries.Length);
    }
}
