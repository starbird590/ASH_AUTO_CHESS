using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public sealed class CriticalFollowupProjectileTests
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
    public void CriticalFollowupProjectile_UsesConfiguredFirepowerPercentageAndCannotCrit()
    {
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Player, 100, 1f);
        UnitLogic target = CreateUnit("Target", UnitFaction.Enemy, 0, 0f);
        GameObject projectilePrefab = new GameObject("Projectile Prefab");
        projectilePrefab.AddComponent<BulletProjectile>();
        createdObjects.Add(projectilePrefab);
        attacker.bulletPrefab = projectilePrefab;

        Assert.IsTrue(attacker.TryLaunchFollowupProjectile(target, 60f));

        BulletProjectile followup = FindSpawnedProjectile(projectilePrefab.GetComponent<BulletProjectile>());
        Assert.IsNotNull(followup);
        Assert.AreEqual(60f, GetPrivateField<float>(followup, "damage"));
        UnitLogic.ProjectileLaunchContext launchContext = GetPrivateField<UnitLogic.ProjectileLaunchContext>(followup, "launchContext");
        Assert.IsFalse(launchContext.canCrit);
    }

    [Test]
    public void CriticalFollowupProjectile_DeadOriginalTargetStillLaunchesWithoutRetargeting()
    {
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Player, 100, 0f);
        UnitLogic originalTarget = CreateUnit("Original Target", UnitFaction.Enemy, 0, 0f);
        CreateUnit("Replacement Target", UnitFaction.Enemy, 0, 0f);
        originalTarget.SetCurrentHp(0);
        GameObject projectilePrefab = new GameObject("Projectile Prefab");
        projectilePrefab.AddComponent<BulletProjectile>();
        createdObjects.Add(projectilePrefab);
        attacker.bulletPrefab = projectilePrefab;

        Assert.IsTrue(attacker.TryLaunchFollowupProjectile(originalTarget, 60f));

        BulletProjectile followup = FindSpawnedProjectile(projectilePrefab.GetComponent<BulletProjectile>());
        Assert.IsNotNull(followup);
        UnitLogic.ProjectileLaunchContext launchContext = GetPrivateField<UnitLogic.ProjectileLaunchContext>(followup, "launchContext");
        Assert.AreSame(originalTarget, launchContext.target);
    }

    [Test]
    public void CriticalFollowupProjectile_DoesNotReacquireTheOriginalTargetAfterRevive()
    {
        UnitLogic attacker = CreateUnit("Attacker", UnitFaction.Player, 100, 0f);
        UnitLogic originalTarget = CreateUnit("Original Target", UnitFaction.Player, 0, 0f);
        originalTarget.transform.position = Vector3.right * 5f;
        GameObject projectilePrefab = new GameObject("Projectile Prefab");
        projectilePrefab.AddComponent<BulletProjectile>();
        createdObjects.Add(projectilePrefab);
        attacker.bulletPrefab = projectilePrefab;
        Assert.IsTrue(attacker.TryLaunchFollowupProjectile(originalTarget, 60f));
        BulletProjectile followup = FindSpawnedProjectile(projectilePrefab.GetComponent<BulletProjectile>());
        Assert.IsNotNull(followup);

        originalTarget.SetCurrentHp(0);
        InvokePrivate(followup, "Update");
        Assert.IsTrue(GetPrivateField<bool>(followup, "targetTrackingLost"));

        originalTarget.ReviveWithHp(100);
        InvokePrivate(followup, "Update");

        Assert.IsTrue(GetPrivateField<bool>(followup, "targetTrackingLost"));
    }

    private UnitLogic CreateUnit(string name, UnitFaction faction, int fireDamage, float critRate)
    {
        GameObject unitObject = new GameObject(name);
        createdObjects.Add(unitObject);
        UnitLogic unit = unitObject.AddComponent<UnitLogic>();
        UnitLogicDataSO data = ScriptableObject.CreateInstance<UnitLogicDataSO>();
        createdObjects.Add(data);
        data.chessName = name;
        data.baseHp = 100;
        data.fireDamage = fireDamage;
        data.fireRate = 1f;
        data.fireSpeed = 1f;
        data.ammo = 10;
        data.critRate = critRate;
        data.critDamage = 2f;
        unit.InitializeFromConfig(data, faction, new List<TraitSO>());
        return unit;
    }

    private BulletProjectile FindSpawnedProjectile(BulletProjectile prefab)
    {
        BulletProjectile[] projectiles = Object.FindObjectsOfType<BulletProjectile>();
        for (int i = 0; i < projectiles.Length; i++)
        {
            if (projectiles[i] != prefab)
            {
                createdObjects.Add(projectiles[i].gameObject);
                return projectiles[i];
            }
        }

        return null;
    }

    private T GetPrivateField<T>(object instance, string fieldName)
    {
        FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(field, fieldName + " was not found.");
        return (T)field.GetValue(instance);
    }

    private static object InvokePrivate(object target, string methodName, params object[] arguments)
    {
        MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(method, methodName + " was not found.");
        return method.Invoke(target, arguments);
    }
}
