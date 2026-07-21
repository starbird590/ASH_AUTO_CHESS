using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class ReviveChargeLedgerTests
{
    private readonly List<Object> createdObjects = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        for (int i = createdObjects.Count - 1; i >= 0; i--)
        {
            if (createdObjects[i] != null)
            {
                Object.DestroyImmediate(createdObjects[i]);
            }
        }

        createdObjects.Clear();
    }

    [Test]
    public void ReviveCharges_AreIndependentPerUnitAndSkillAndResetForTheNextBattle()
    {
        ReviveChargeLedger ledger = new ReviveChargeLedger();
        UnitLogic firstUnit = CreateUnit("First");
        UnitLogic secondUnit = CreateUnit("Second");

        ledger.BeginDeath(firstUnit);
        Assert.IsTrue(ledger.TryConsume(firstUnit, "S00301", 2));
        ledger.EndDeath(firstUnit);

        ledger.BeginDeath(firstUnit);
        Assert.IsTrue(ledger.TryConsume(firstUnit, "S00301", 2));
        ledger.EndDeath(firstUnit);

        ledger.BeginDeath(firstUnit);
        Assert.IsFalse(ledger.TryConsume(firstUnit, "S00301", 2));
        Assert.IsTrue(ledger.TryConsume(firstUnit, "S00302", 1));
        ledger.EndDeath(firstUnit);

        ledger.BeginDeath(secondUnit);
        Assert.IsTrue(ledger.TryConsume(secondUnit, "S00301", 1));
        ledger.EndDeath(secondUnit);

        ledger.Clear();
        ledger.BeginDeath(firstUnit);
        Assert.IsTrue(ledger.TryConsume(firstUnit, "S00301", 2));
    }

    [Test]
    public void ReviveCharges_AllowOnlyOneReviveSkillForTheSameDeath()
    {
        ReviveChargeLedger ledger = new ReviveChargeLedger();
        UnitLogic unit = CreateUnit("Self Destruct Unit");

        ledger.BeginDeath(unit);

        Assert.IsTrue(ledger.TryConsume(unit, "S00301", 1));
        Assert.IsFalse(ledger.TryConsume(unit, "S00302", 1));

        ledger.EndDeath(unit);
        ledger.BeginDeath(unit);
        Assert.IsTrue(ledger.TryConsume(unit, "S00302", 1));
    }

    private UnitLogic CreateUnit(string unitName)
    {
        GameObject unitObject = new GameObject(unitName);
        createdObjects.Add(unitObject);
        return unitObject.AddComponent<UnitLogic>();
    }
}
