// PROTOTYPE — throwaway battle approximation, not production Unity combat code.
// Question: Are the confirmed player/enemy templates and 10-stage encounter curve
// roughly ready for in-engine testing before skills, traits and boss mechanics exist?

namespace PrototypeBattleSimulation;

public enum Team
{
    Player,
    Enemy
}

public enum Profession
{
    Armor,
    Supply,
    Shooter,
    Bayonet,
    Logistics
}

public sealed record CostTemplate(int Hp, int FireDamage, double FireRate, int BayonetDamage, double BayonetRate);

public sealed record ProfessionTemplate(
    double HpMultiplier,
    double FireArmorMultiplier,
    double BayonetArmorMultiplier,
    double FireDamageMultiplier,
    double FireRateMultiplier,
    double RemoteSeconds,
    double BayonetDamageMultiplier,
    double BayonetRateMultiplier,
    double FireRange,
    double MoveSpeed,
    int Threat);

public sealed record BaseUnit(string Id, int Cost, Profession Profession);

public sealed record CombatStats(
    string Id,
    Profession Profession,
    int Cost,
    int MaxHp,
    int FireArmor,
    int BayonetArmor,
    int FireDamage,
    double FireRate,
    int Ammo,
    double FireRange,
    int BayonetDamage,
    double BayonetRate,
    double MoveSpeed,
    int Threat,
    bool IsBoss);

public sealed record StandardLineup(int Stage, int ShopLevel, int UnitCount, int TwoStarCount, int ThreeStarCount, double TargetWinRate);

public sealed record EnemySpawn(string EnemyId, double TimeSeconds, int Count = 1, bool RequiresBossAlive = false);

public sealed record Encounter(int Stage, string Name, double TargetBudget, IReadOnlyList<EnemySpawn> Spawns);

public sealed record BattleOutcome(
    bool PlayerWon,
    double DurationSeconds,
    int PlayerSurvivors,
    double PlayerRemainingHpRatio,
    bool PlayerReachedBayonet,
    bool EnemyReachedBayonet,
    double? FirstBayonetTime);

public sealed record StageSummary(
    int Stage,
    string Name,
    int Runs,
    double TargetWinRate,
    double WinRate,
    double MedianDuration,
    double P90Duration,
    double AveragePlayerSurvivors,
    double AveragePlayerRemainingHpRatio,
    double PlayerBayonetBattleRate,
    double EnemyBayonetBattleRate,
    double? AverageFirstBayonetTime)
{
    public string Verdict
    {
        get
        {
            double delta = WinRate - TargetWinRate;
            if (delta > 0.10)
            {
                return "明显偏易";
            }

            if (delta < -0.10)
            {
                return "明显偏难";
            }

            return "接近目标";
        }
    }
}

internal sealed class UnitState
{
    public UnitState(CombatStats stats, Team team, string instanceId, double x, double y)
    {
        Stats = stats;
        Team = team;
        InstanceId = instanceId;
        X = x;
        Y = y;
        Hp = stats.MaxHp;
        Ammo = stats.Ammo;
    }

    public CombatStats Stats { get; }
    public Team Team { get; }
    public string InstanceId { get; }
    public int Hp { get; set; }
    public int Ammo { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Cooldown { get; set; }
    public double? BayonetEnteredAt { get; set; }
    public bool IsAlive => Hp > 0;
    public bool IsBayonet => Ammo <= 0;
}

public sealed class BattleSimulationLogic
{
    public const double TimeLimitSeconds = 90.0;
    private const double TickSeconds = 0.10;
    private const double CritRate = 0.05;
    private const double CritDamage = 1.50;

    private static readonly IReadOnlyDictionary<int, CostTemplate> CostTemplates = new Dictionary<int, CostTemplate>
    {
        [1] = new(75, 7, 1.00, 5, 1.00),
        [2] = new(80, 8, 1.00, 6, 1.00),
        [3] = new(90, 8, 1.05, 6, 1.05),
        [4] = new(100, 9, 1.05, 7, 1.05),
        [5] = new(105, 9, 1.17, 7, 1.10)
    };

    private static readonly IReadOnlyDictionary<Profession, ProfessionTemplate> ProfessionTemplates = new Dictionary<Profession, ProfessionTemplate>
    {
        [Profession.Armor] = new(1.15, 1.20, 1.20, 0.85, 0.90, 8, 0.85, 0.90, 2, 0.80, 20),
        [Profession.Supply] = new(0.95, 0.90, 0.90, 0.75, 0.90, 8, 0.75, 0.90, 3, 0.90, 7),
        [Profession.Shooter] = new(0.85, 0.80, 0.70, 1.10, 1.15, 8, 0.60, 0.90, 3, 1.00, 8),
        [Profession.Bayonet] = new(1.10, 1.00, 1.20, 0.65, 0.80, 5, 1.15, 1.15, 1, 1.20, 12),
        [Profession.Logistics] = new(0.90, 0.80, 0.80, 0.65, 0.85, 8, 0.65, 0.85, 2, 0.80, 5)
    };

    private static readonly IReadOnlyList<BaseUnit> PlayerBases = new List<BaseUnit>
    {
        new("A101", 1, Profession.Armor),
        new("A113", 1, Profession.Supply),
        new("A202", 2, Profession.Armor),
        new("A204", 2, Profession.Logistics),
        new("A210", 2, Profession.Bayonet),
        new("A303", 3, Profession.Armor),
        new("A305", 3, Profession.Shooter),
        new("A307", 3, Profession.Logistics),
        new("A406", 4, Profession.Armor),
        new("A408", 4, Profession.Supply),
        new("A411", 4, Profession.Bayonet),
        new("A415", 4, Profession.Shooter),
        new("A509", 5, Profession.Shooter),
        new("A512", 5, Profession.Supply),
        new("A514", 5, Profession.Bayonet)
    };

    private static readonly IReadOnlyDictionary<int, double[]> ShopWeights = new Dictionary<int, double[]>
    {
        [1] = [100, 0, 0, 0, 0],
        [2] = [75, 25, 0, 0, 0],
        [3] = [45, 40, 15, 0, 0],
        [4] = [20, 35, 35, 10, 0],
        [5] = [10, 20, 30, 25, 15]
    };

    public static readonly IReadOnlyDictionary<int, StandardLineup> StandardLineups = new Dictionary<int, StandardLineup>
    {
        [1] = new(1, 1, 5, 0, 0, 0.875),
        [2] = new(2, 1, 5, 1, 0, 0.70),
        [3] = new(3, 2, 7, 1, 0, 0.70),
        [4] = new(4, 2, 7, 2, 0, 0.575),
        [5] = new(5, 3, 9, 2, 0, 0.575),
        [6] = new(6, 3, 9, 3, 0, 0.70),
        [7] = new(7, 4, 10, 3, 0, 0.575),
        [8] = new(8, 4, 10, 4, 0, 0.575),
        [9] = new(9, 5, 10, 5, 0, 0.575),
        [10] = new(10, 5, 10, 6, 1, 0.475)
    };

    public static readonly IReadOnlyDictionary<int, Encounter> Encounters = new Dictionary<int, Encounter>
    {
        [1] = new(1, "基础教学", 2, [new("E1011", 0), new("E1131", 0)]),
        [2] = new(2, "数量压力", 3, [new("E1011", 0, 2), new("E1131", 0)]),
        [3] = new(3, "前后排", 4, [new("E2101", 0), new("E1011", 0, 2), new("E1131", 0)]),
        [4] = new(4, "首个精英", 5, [new("E2022", 0), new("E3031", 0), new("E4151", 0)]),
        [5] = new(5, "中期母巢", 7, [new("E1013", 0), new("E1131", 0), new("E2101", 8, 1, true)]),
        [6] = new(6, "支援体系", 7, [new("E3032", 0), new("E1132", 0), new("E3051", 0), new("E4151", 0)]),
        [7] = new(7, "护甲考验", 9, [new("E4062", 0), new("E5092", 0), new("E2021", 0), new("E3051", 0), new("E2041", 0)]),
        [8] = new(8, "突袭压力", 11, [new("E5142", 0), new("E5092", 0), new("E4061", 0), new("E4081", 0), new("E3051", 0), new("E3071", 0)]),
        [9] = new(9, "综合精英战", 13, [new("E4062", 0), new("E5092", 0), new("E5121", 0), new("E4151", 0), new("E3031", 0), new("E3051", 0), new("E2041", 0), new("E2101", 0)]),
        [10] = new(10, "最终Boss", 17.1, [new("E5143", 0), new("E1012", 0, 2), new("E5091", 0), new("E5121", 0), new("E2021", 8, 1, true), new("E2101", 16, 1, true)])
    };

    public StageSummary RunStage(int stage, int runs, int seed, bool applyBossReserveAsHp, double enemyScale = 1.0)
    {
        if (!StandardLineups.TryGetValue(stage, out StandardLineup? lineup) || !Encounters.TryGetValue(stage, out Encounter? encounter))
        {
            throw new ArgumentOutOfRangeException(nameof(stage));
        }

        var rng = new Random(seed);
        var outcomes = new List<BattleOutcome>(runs);
        for (int i = 0; i < runs; i++)
        {
            outcomes.Add(RunBattle(lineup, encounter, rng, applyBossReserveAsHp, enemyScale));
        }

        double[] durations = outcomes.Select(x => x.DurationSeconds).OrderBy(x => x).ToArray();
        double[] firstBayonetTimes = outcomes.Where(x => x.FirstBayonetTime.HasValue).Select(x => x.FirstBayonetTime!.Value).ToArray();
        return new StageSummary(
            stage,
            encounter.Name,
            runs,
            lineup.TargetWinRate,
            outcomes.Count(x => x.PlayerWon) / (double)runs,
            Percentile(durations, 0.50),
            Percentile(durations, 0.90),
            outcomes.Average(x => x.PlayerSurvivors),
            outcomes.Average(x => x.PlayerRemainingHpRatio),
            outcomes.Count(x => x.PlayerReachedBayonet) / (double)runs,
            outcomes.Count(x => x.EnemyReachedBayonet) / (double)runs,
            firstBayonetTimes.Length == 0 ? null : firstBayonetTimes.Average());
    }

    private BattleOutcome RunBattle(StandardLineup lineup, Encounter encounter, Random rng, bool applyBossReserveAsHp, double enemyScale)
    {
        List<UnitState> players = BuildPlayerLineup(lineup, rng);
        var enemies = new List<UnitState>();
        var pending = encounter.Spawns.OrderBy(x => x.TimeSeconds).ToList();
        int enemySerial = 0;
        double time = 0;

        SpawnDueEnemies(pending, enemies, time, rng, applyBossReserveAsHp && encounter.Stage == 10, enemyScale, ref enemySerial);

        while (time < TimeLimitSeconds)
        {
            if (!players.Any(x => x.IsAlive))
            {
                return BuildOutcome(false, time, players, enemies);
            }

            bool enemyBossAlive = enemies.Any(x => x.IsAlive && x.Stats.IsBoss);
            pending.RemoveAll(x => x.RequiresBossAlive && !enemyBossAlive);
            if (!enemies.Any(x => x.IsAlive) && pending.Count == 0)
            {
                return BuildOutcome(true, time, players, enemies);
            }

            var turnOrder = players.Concat(enemies).Where(x => x.IsAlive).ToList();
            Shuffle(turnOrder, rng);
            foreach (UnitState unit in turnOrder)
            {
                TickUnit(unit, unit.Team == Team.Player ? enemies : players, time, rng);
            }

            time += TickSeconds;
            SpawnDueEnemies(pending, enemies, time, rng, applyBossReserveAsHp && encounter.Stage == 10, enemyScale, ref enemySerial);
        }

        return BuildOutcome(false, TimeLimitSeconds, players, enemies);
    }

    private static BattleOutcome BuildOutcome(bool playerWon, double time, IReadOnlyList<UnitState> players, IReadOnlyList<UnitState> enemies)
    {
        UnitState[] livingPlayers = players.Where(x => x.IsAlive).ToArray();
        double hpRatio = players.Count == 0 ? 0 : livingPlayers.Sum(x => x.Hp) / (double)players.Sum(x => x.Stats.MaxHp);
        double[] bayonetTimes = players.Concat(enemies).Where(x => x.BayonetEnteredAt.HasValue).Select(x => x.BayonetEnteredAt!.Value).ToArray();
        return new BattleOutcome(
            playerWon,
            time,
            livingPlayers.Length,
            hpRatio,
            players.Any(x => x.BayonetEnteredAt.HasValue),
            enemies.Any(x => x.BayonetEnteredAt.HasValue),
            bayonetTimes.Length == 0 ? null : bayonetTimes.Min());
    }

    private static void TickUnit(UnitState unit, IReadOnlyList<UnitState> opponents, double time, Random rng)
    {
        if (!unit.IsAlive)
        {
            return;
        }

        unit.Cooldown -= TickSeconds;
        UnitState? target = SelectTarget(unit, opponents);
        if (target == null)
        {
            return;
        }

        double range = unit.IsBayonet ? 1.0 : unit.Stats.FireRange;
        double distance = Distance(unit, target);
        if (distance > range + 0.001)
        {
            MoveToward(unit, target, Math.Min(unit.Stats.MoveSpeed * TickSeconds, Math.Max(0, distance - range)));
            return;
        }

        if (unit.Cooldown > 0)
        {
            return;
        }

        bool bayonet = unit.IsBayonet;
        int baseDamage = bayonet ? unit.Stats.BayonetDamage : unit.Stats.FireDamage;
        double attackRate = bayonet ? unit.Stats.BayonetRate : unit.Stats.FireRate;
        int armor = bayonet ? target.Stats.BayonetArmor : target.Stats.FireArmor;
        double rawDamage = rng.NextDouble() <= CritRate ? baseDamage * CritDamage : baseDamage;
        int finalDamage = Math.Max(1, (int)Math.Ceiling(rawDamage * 100.0 / (100.0 + Math.Max(0, armor)) - 1e-9));
        target.Hp = Math.Max(0, target.Hp - finalDamage);

        if (bayonet)
        {
            int backlash = (int)Math.Ceiling(5 + unit.Stats.MaxHp * 0.01 - 1e-9);
            unit.Hp = Math.Max(0, unit.Hp - backlash);
        }
        else
        {
            unit.Ammo = Math.Max(0, unit.Ammo - 1);
            if (unit.Ammo == 0 && !unit.BayonetEnteredAt.HasValue)
            {
                unit.BayonetEnteredAt = time;
            }
        }

        unit.Cooldown += 1.0 / Math.Max(0.01, attackRate);
    }

    private static UnitState? SelectTarget(UnitState attacker, IReadOnlyList<UnitState> opponents)
    {
        IEnumerable<UnitState> living = opponents.Where(x => x.IsAlive);
        if (attacker.Team == Team.Player)
        {
            return living.OrderBy(x => Distance(attacker, x)).ThenBy(x => x.InstanceId, StringComparer.Ordinal).FirstOrDefault();
        }

        return living.OrderByDescending(x => x.Stats.Threat).ThenBy(x => Distance(attacker, x)).ThenBy(x => x.InstanceId, StringComparer.Ordinal).FirstOrDefault();
    }

    private static void MoveToward(UnitState unit, UnitState target, double amount)
    {
        if (amount <= 0)
        {
            return;
        }

        double dx = target.X - unit.X;
        double dy = target.Y - unit.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance <= 0.0001)
        {
            return;
        }

        unit.X += dx / distance * amount;
        unit.Y += dy / distance * amount;
    }

    private static double Distance(UnitState a, UnitState b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static List<UnitState> BuildPlayerLineup(StandardLineup lineup, Random rng)
    {
        var selected = new List<BaseUnit>();
        selected.Add(DrawBase(lineup.ShopLevel, rng, [Profession.Armor]));
        if (lineup.UnitCount > 1)
        {
            selected.Add(DrawBase(lineup.ShopLevel, rng, [Profession.Shooter, Profession.Bayonet]));
        }

        if (lineup.UnitCount > 2)
        {
            selected.Add(DrawBase(lineup.ShopLevel, rng, [Profession.Supply, Profession.Logistics]));
        }

        while (selected.Count < lineup.UnitCount)
        {
            selected.Add(DrawBase(lineup.ShopLevel, rng, null));
        }

        int[] stars = Enumerable.Repeat(1, selected.Count).ToArray();
        int[] upgradeOrder = Enumerable.Range(0, selected.Count)
            .OrderBy(i => selected[i].Cost)
            .ThenBy(_ => rng.Next())
            .ToArray();

        int cursor = 0;
        for (int i = 0; i < lineup.ThreeStarCount && cursor < upgradeOrder.Length; i++, cursor++)
        {
            stars[upgradeOrder[cursor]] = 3;
        }

        for (int i = 0; i < lineup.TwoStarCount && cursor < upgradeOrder.Length; i++, cursor++)
        {
            stars[upgradeOrder[cursor]] = 2;
        }

        var units = new List<UnitState>();
        int front = 0;
        int back = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            BaseUnit definition = selected[i];
            CombatStats stats = BuildPlayerStats(definition, stars[i]);
            bool frontline = definition.Profession is Profession.Armor or Profession.Bayonet;
            int slot = frontline ? front++ : back++;
            double x = slot % 5;
            double y = frontline ? 1 : 0;
            units.Add(new UnitState(stats, Team.Player, $"{stats.Id}#{i}", x, y));
        }

        return units;
    }

    private static BaseUnit DrawBase(int shopLevel, Random rng, IReadOnlyCollection<Profession>? preferred)
    {
        double[] weights = ShopWeights[shopLevel];
        List<BaseUnit> candidates = PlayerBases
            .Where(x => weights[x.Cost - 1] > 0 && (preferred == null || preferred.Contains(x.Profession)))
            .ToList();
        if (candidates.Count == 0)
        {
            candidates = PlayerBases.Where(x => weights[x.Cost - 1] > 0).ToList();
        }

        double total = candidates.Sum(x => weights[x.Cost - 1] / PlayerBases.Count(y => y.Cost == x.Cost));
        double roll = rng.NextDouble() * total;
        foreach (BaseUnit candidate in candidates)
        {
            roll -= weights[candidate.Cost - 1] / PlayerBases.Count(x => x.Cost == candidate.Cost);
            if (roll <= 0)
            {
                return candidate;
            }
        }

        return candidates[^1];
    }

    private static void SpawnDueEnemies(
        List<EnemySpawn> pending,
        List<UnitState> enemies,
        double time,
        Random rng,
        bool applyBossReserveAsHp,
        double enemyScale,
        ref int serial)
    {
        EnemySpawn[] due = pending.Where(x => x.TimeSeconds <= time + 0.0001).ToArray();
        foreach (EnemySpawn spawn in due)
        {
            bool bossAlive = enemies.Any(x => x.IsAlive && x.Stats.IsBoss);
            if (!spawn.RequiresBossAlive || bossAlive)
            {
                for (int i = 0; i < spawn.Count; i++)
                {
                    CombatStats stats = BuildEnemyStats(spawn.EnemyId, applyBossReserveAsHp, enemyScale);
                    bool frontline = stats.Profession is Profession.Armor or Profession.Bayonet;
                    int rowCount = enemies.Count(x => x.IsAlive && (x.Stats.Profession is Profession.Armor or Profession.Bayonet) == frontline);
                    double x = (rowCount + rng.Next(0, 5)) % 5;
                    double y = frontline ? 3 : 4;
                    enemies.Add(new UnitState(stats, Team.Enemy, $"{stats.Id}#{serial++}", x, y));
                }
            }

            pending.Remove(spawn);
        }
    }

    private static CombatStats BuildPlayerStats(BaseUnit definition, int star)
    {
        CostTemplate cost = CostTemplates[definition.Cost];
        ProfessionTemplate profession = ProfessionTemplates[definition.Profession];
        double starMultiplier = star switch
        {
            2 => 1.80,
            3 => 3.24,
            _ => 1.00
        };

        double fireRate = RoundTwo(cost.FireRate * profession.FireRateMultiplier);
        double bayonetRate = RoundTwo(cost.BayonetRate * profession.BayonetRateMultiplier);
        int ammo = RoundHalfUp(profession.RemoteSeconds * fireRate);
        return new CombatStats(
            definition.Id + star,
            definition.Profession,
            definition.Cost,
            RoundHalfUp(cost.Hp * profession.HpMultiplier * starMultiplier),
            RoundHalfUp(10 * profession.FireArmorMultiplier),
            RoundHalfUp(10 * profession.BayonetArmorMultiplier),
            RoundHalfUp(cost.FireDamage * profession.FireDamageMultiplier * starMultiplier),
            fireRate,
            ammo,
            profession.FireRange,
            RoundHalfUp(cost.BayonetDamage * profession.BayonetDamageMultiplier * starMultiplier),
            bayonetRate,
            profession.MoveSpeed,
            profession.Threat,
            false);
    }

    private static CombatStats BuildEnemyStats(string enemyId, bool applyBossReserveAsHp, double enemyScale)
    {
        int rank = enemyId[^1] - '0';
        string baseId = "A" + enemyId.Substring(1, 3);
        BaseUnit definition = PlayerBases.Single(x => x.Id == baseId);
        CombatStats player = BuildPlayerStats(definition, 1);
        (double hpMultiplier, double damageMultiplier, double armorMultiplier) = rank switch
        {
            1 => (0.80, 0.75, 0.80),
            2 => (1.50, 1.10, 1.10),
            3 => (5.00, 1.35, 1.25),
            _ => throw new InvalidOperationException("Enemy rank suffix must be 1, 2 or 3.")
        };

        int hp = RoundHalfUp(player.MaxHp * hpMultiplier * enemyScale);
        if (rank == 3 && applyBossReserveAsHp)
        {
            hp = RoundHalfUp(hp * (1.0 + 0.75 / 7.25));
        }

        return player with
        {
            Id = enemyId,
            MaxHp = hp,
            FireArmor = RoundHalfUp(player.FireArmor * armorMultiplier),
            BayonetArmor = RoundHalfUp(player.BayonetArmor * armorMultiplier),
            FireDamage = RoundHalfUp(player.FireDamage * damageMultiplier * enemyScale),
            BayonetDamage = RoundHalfUp(player.BayonetDamage * damageMultiplier * enemyScale),
            IsBoss = rank == 3
        };
    }

    private static int RoundHalfUp(double value) => (int)Math.Floor(value + 0.5 + 1e-9);

    private static double RoundTwo(double value) => Math.Floor(value * 100 + 0.5 + 1e-9) / 100.0;

    private static double Percentile(IReadOnlyList<double> sorted, double percentile)
    {
        if (sorted.Count == 0)
        {
            return 0;
        }

        int index = (int)Math.Round((sorted.Count - 1) * percentile, MidpointRounding.AwayFromZero);
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    private static void Shuffle<T>(IList<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
