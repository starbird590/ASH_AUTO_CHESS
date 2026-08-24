using PrototypeBattleSimulation;

const string Bold = "\x1b[1m";
const string Dim = "\x1b[2m";
const string Reset = "\x1b[0m";

var logic = new BattleSimulationLogic();

if (args.Length > 0)
{
    RunCommandLine(logic, args);
    return;
}

RunInteractive(logic);

static void RunCommandLine(BattleSimulationLogic logic, string[] args)
{
    int runs = ReadIntArg(args, "--runs", 1000);
    int seed = ReadIntArg(args, "--seed", 590);
    double enemyScale = ReadDoubleArg(args, "--enemy-scale", 1.0);
    bool bossReserve = args.Contains("--boss-reserve", StringComparer.OrdinalIgnoreCase);
    int stage = ReadIntArg(args, "--stage", 0);

    IReadOnlyList<int> stages = stage is >= 1 and <= 10 ? [stage] : Enumerable.Range(1, 10).ToArray();
    Console.WriteLine("PROTOTYPE — simplified combat, not Unity parity");
    Console.WriteLine($"runs/stage={runs}, seed={seed}, bossReserveAsHp={bossReserve}, enemyScale={enemyScale:F2}");
    PrintHeader();
    foreach (int currentStage in stages)
    {
        StageSummary summary = logic.RunStage(currentStage, runs, seed + currentStage * 100_003, bossReserve, enemyScale);
        PrintSummary(summary);
    }
}

static void RunInteractive(BattleSimulationLogic logic)
{
    int stage = 1;
    int runs = 1000;
    int seed = 590;
    bool bossReserve = false;
    StageSummary? last = null;
    List<StageSummary>? all = null;

    while (true)
    {
        Console.Clear();
        Console.WriteLine($"{Bold}PROTOTYPE — 灰烬自走棋基础战斗模拟{Reset}");
        Console.WriteLine($"{Dim}简化二维移动、瞬时弹道、无技能、无羁绊；不会写入游戏数据。{Reset}\n");
        Console.WriteLine($"{Bold}当前关卡{Reset}: {stage}  {BattleSimulationLogic.Encounters[stage].Name}");
        Console.WriteLine($"{Bold}样本数{Reset}: {runs}");
        Console.WriteLine($"{Bold}随机种子{Reset}: {seed}");
        Console.WriteLine($"{Bold}第10关0.75预算等效生命{Reset}: {(bossReserve ? "开启" : "关闭")}");

        if (last != null)
        {
            Console.WriteLine();
            PrintHeader();
            PrintSummary(last);
        }

        if (all != null)
        {
            Console.WriteLine();
            PrintHeader();
            foreach (StageSummary summary in all)
            {
                PrintSummary(summary);
            }
        }

        Console.WriteLine($"\n{Bold}[r]{Reset} 跑当前关  {Bold}[a]{Reset} 跑全部  {Bold}[n/p]{Reset} 下一/上一关");
        Console.WriteLine($"{Bold}[+/-]{Reset} 调整样本  {Bold}[m]{Reset} 切换Boss预留  {Bold}[q]{Reset} 退出");
        ConsoleKeyInfo key = Console.ReadKey(true);
        switch (key.KeyChar)
        {
            case 'r':
                last = logic.RunStage(stage, runs, seed + stage * 100_003, bossReserve);
                all = null;
                break;
            case 'a':
                all = Enumerable.Range(1, 10)
                    .Select(x => logic.RunStage(x, runs, seed + x * 100_003, bossReserve))
                    .ToList();
                last = null;
                break;
            case 'n':
                stage = stage == 10 ? 1 : stage + 1;
                last = null;
                all = null;
                break;
            case 'p':
                stage = stage == 1 ? 10 : stage - 1;
                last = null;
                all = null;
                break;
            case '+':
            case '=':
                runs = Math.Min(20_000, runs * 2);
                break;
            case '-':
                runs = Math.Max(100, runs / 2);
                break;
            case 'm':
                bossReserve = !bossReserve;
                last = null;
                all = null;
                break;
            case 'q':
                return;
        }
    }
}

static int ReadIntArg(string[] args, string name, int fallback)
{
    int index = Array.FindIndex(args, x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
    return index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out int value) ? value : fallback;
}

static double ReadDoubleArg(string[] args, string name, double fallback)
{
    int index = Array.FindIndex(args, x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
    return index >= 0 && index + 1 < args.Length &&
        double.TryParse(args[index + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value)
        ? Math.Max(0.01, value)
        : fallback;
}

static void PrintHeader()
{
    Console.WriteLine("关  名称       目标    胜率    中位时长  P90时长  存活  剩余血  玩家白刃  敌方白刃  判断");
}

static void PrintSummary(StageSummary x)
{
    Console.WriteLine(
        $"{x.Stage,2}  {x.Name,-8}  {x.TargetWinRate,5:P0}  {x.WinRate,6:P1}  " +
        $"{x.MedianDuration,7:F1}s  {x.P90Duration,6:F1}s  {x.AveragePlayerSurvivors,4:F1}  " +
        $"{x.AveragePlayerRemainingHpRatio,6:P0}  {x.PlayerBayonetBattleRate,7:P0}  " +
        $"{x.EnemyBayonetBattleRate,7:P0}  {x.Verdict}");
}
