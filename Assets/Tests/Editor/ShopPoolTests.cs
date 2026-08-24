using NUnit.Framework;
using UnityEngine;

public sealed class ShopPoolTests
{
    [Test]
    public void Build_ExcludesAnOtherwiseEligibleUnitWhenShopRecruitabilityIsUnconfigured()
    {
        UnitLogicDataSO unconfiguredUnit = CreateEligibleUnit("Unconfigured");
        UnitLogicDataSO recruitableUnit = CreateEligibleUnit("Recruit");
        recruitableUnit.isShopRecruitable = true;
        ShopPool pool = new ShopPool(null, 5);

        pool.Build(new[] { unconfiguredUnit, recruitableUnit });

        CollectionAssert.AreEquivalent(new[] { "Recruit" }, pool.UnitIds);
    }

    private static UnitLogicDataSO CreateEligibleUnit(string chessId)
    {
        UnitLogicDataSO unit = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        unit.chessId = chessId;
        unit.faction = 0;
        unit.unitTier = 1;
        unit.unitPrice = 1;
        unit.unitRare = 1;
        return unit;
    }
}
