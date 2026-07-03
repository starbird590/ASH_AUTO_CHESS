using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class MapNodeData
{
    public string NodeId;
    public int LayerIndex;
    public List<string> BattleWaveIds = new List<string>();
    public List<string> NextNodeIds = new List<string>();
    public int BaseReward;
    public int VictoryBonus;
    public int DefeatBonus;

    public string GetRandomBattleWaveId()
    {
        if (BattleWaveIds == null || BattleWaveIds.Count == 0)
        {
            Debug.LogWarning("[MapNodeData] Node " + NodeId + " has no battle wave candidates. Returning empty wave id.");
            return string.Empty;
        }

        return BattleWaveIds[UnityEngine.Random.Range(0, BattleWaveIds.Count)];
    }

    public bool HasNextNode(MapNodeData targetNode)
    {
        return targetNode != null && HasNextNodeId(targetNode.NodeId);
    }

    public bool HasNextNodeId(string targetNodeId)
    {
        if (string.IsNullOrWhiteSpace(targetNodeId) || NextNodeIds == null)
        {
            return false;
        }

        for (int i = 0; i < NextNodeIds.Count; i++)
        {
            if (string.Equals(NextNodeIds[i], targetNodeId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}

[Serializable]
public sealed class WaveEnemyConfigData
{
    public string ChessId;
    public Vector2Int GridPosition;
}

[Serializable]
public sealed class BossInfoData
{
    public string BossChessId;
    public Vector2Int GridPosition;
    public List<string> SpawnPoolChessIds = new List<string>();

    public bool HasBossChessId => !string.IsNullOrWhiteSpace(BossChessId);
}

[Serializable]
public sealed class BossSpawnData
{
    public float BaseSpawnInterval = 6f;
    public float EnrageAcceleration = 0.05f;
    public float MinSpawnInterval = 1.2f;
}

[Serializable]
public sealed class WaveNodeData
{
    public string WaveId;
    public List<WaveEnemyConfigData> InitialEnemyConfigs = new List<WaveEnemyConfigData>();
    public bool HasBoss;
    public BossInfoData BossInfo = new BossInfoData();
    public BossSpawnData BossSpawn = new BossSpawnData();
}

public enum WavePlanSource
{
    None,
    Csv,
    InspectorWave,
    InspectorDefault
}

public enum WaveSpawnPayloadType
{
    None,
    ChessId,
    Prefab
}

public sealed class WaveSpawnPlan
{
    public WaveSpawnPayloadType PayloadType { get; private set; }
    public string ChessId { get; private set; }
    public GameObject Prefab { get; private set; }
    public Vector2Int GridPosition { get; private set; }
    public bool OverrideBossStats { get; private set; }
    public int BossMaxHp { get; private set; }
    public int BossArmor { get; private set; }
    public int BossThreatValue { get; private set; }

    public bool HasPayload
    {
        get
        {
            return PayloadType == WaveSpawnPayloadType.ChessId
                ? !string.IsNullOrWhiteSpace(ChessId)
                : PayloadType == WaveSpawnPayloadType.Prefab && Prefab != null;
        }
    }

    public static WaveSpawnPlan FromChessId(string chessId, Vector2Int gridPosition)
    {
        return new WaveSpawnPlan
        {
            PayloadType = WaveSpawnPayloadType.ChessId,
            ChessId = string.IsNullOrWhiteSpace(chessId) ? string.Empty : chessId.Trim(),
            GridPosition = gridPosition
        };
    }

    public static WaveSpawnPlan FromPrefab(GameObject prefab, Vector2Int gridPosition)
    {
        return new WaveSpawnPlan
        {
            PayloadType = WaveSpawnPayloadType.Prefab,
            Prefab = prefab,
            GridPosition = gridPosition
        };
    }

    public WaveSpawnPlan WithBossStatOverrides(int maxHp, int armor, int threatValue)
    {
        OverrideBossStats = true;
        BossMaxHp = Mathf.Max(1, maxHp);
        BossArmor = Mathf.Max(0, armor);
        BossThreatValue = Mathf.Max(0, threatValue);
        return this;
    }
}

public sealed class WavePlanTiming
{
    public float BaseSpawnInterval { get; private set; }
    public float EnrageAcceleration { get; private set; }
    public float MinSpawnInterval { get; private set; }

    public WavePlanTiming(float baseSpawnInterval, float enrageAcceleration, float minSpawnInterval)
    {
        BaseSpawnInterval = Mathf.Max(0.1f, baseSpawnInterval);
        EnrageAcceleration = Mathf.Max(0f, enrageAcceleration);
        MinSpawnInterval = Mathf.Max(0.1f, minSpawnInterval);
    }

    public float GetInterval(float elapsedSeconds)
    {
        float interval = BaseSpawnInterval - Mathf.Max(0f, elapsedSeconds) * EnrageAcceleration;
        return Mathf.Max(MinSpawnInterval, interval);
    }
}

public sealed class WavePlan
{
    public string WaveId { get; private set; }
    public WavePlanSource Source { get; private set; }
    public List<WaveSpawnPlan> InitialSpawns { get; private set; }
    public WaveSpawnPlan BossSpawn { get; private set; }
    public List<WaveSpawnPlan> ReinforcementPool { get; private set; }
    public WavePlanTiming Timing { get; private set; }

    public bool HasBoss
    {
        get { return BossSpawn != null && BossSpawn.HasPayload; }
    }

    public bool HasReinforcements
    {
        get { return ReinforcementPool != null && ReinforcementPool.Count > 0; }
    }

    public WavePlan(
        string waveId,
        WavePlanSource source,
        List<WaveSpawnPlan> initialSpawns,
        WaveSpawnPlan bossSpawn,
        List<WaveSpawnPlan> reinforcementPool,
        WavePlanTiming timing)
    {
        WaveId = string.IsNullOrWhiteSpace(waveId) ? string.Empty : waveId.Trim();
        Source = source;
        InitialSpawns = initialSpawns ?? new List<WaveSpawnPlan>();
        BossSpawn = bossSpawn;
        ReinforcementPool = reinforcementPool ?? new List<WaveSpawnPlan>();
        Timing = timing ?? new WavePlanTiming(6f, 0.05f, 1.2f);
    }

    public static WavePlan Empty(string waveId, WavePlanSource source)
    {
        return new WavePlan(
            waveId,
            source,
            new List<WaveSpawnPlan>(),
            null,
            new List<WaveSpawnPlan>(),
            new WavePlanTiming(6f, 0.05f, 1.2f));
    }

    public WaveSpawnPlan GetRandomReinforcement()
    {
        if (!HasReinforcements)
        {
            return null;
        }

        return ReinforcementPool[UnityEngine.Random.Range(0, ReinforcementPool.Count)];
    }
}

public sealed class WavePlanResolver
{
    private bool warnedMissingTableWave;
    private bool warnedMissingFallbackWave;

    public void ResetWarnings()
    {
        warnedMissingTableWave = false;
        warnedMissingFallbackWave = false;
    }

    public WavePlan ResolveCurrent(
        StageMapManager stageMapManager,
        IReadOnlyList<EnemyWaveConfig> fallbackWaveConfigs,
        IReadOnlyList<InitialEnemyConfig> defaultInitialEnemyConfigs)
    {
        string currentWaveId = stageMapManager != null ? stageMapManager.CurrentBattleWaveId : string.Empty;

        if (stageMapManager != null)
        {
            bool hasWaveTableRows;
            if (stageMapManager.TryGetCurrentWaveNode(out WaveNodeData tableWave, out hasWaveTableRows) && tableWave != null)
            {
                return BuildCsvPlan(tableWave);
            }

            if (hasWaveTableRows)
            {
                WarnMissingTableWaveOnce(currentWaveId);
                return WavePlan.Empty(currentWaveId, WavePlanSource.Csv);
            }
        }

        EnemyWaveConfig fallbackWave = FindFallbackWave(currentWaveId, fallbackWaveConfigs);
        if (fallbackWave != null)
        {
            return BuildInspectorWavePlan(currentWaveId, fallbackWave, defaultInitialEnemyConfigs);
        }

        if (!string.IsNullOrWhiteSpace(currentWaveId))
        {
            WarnMissingFallbackWaveOnce(currentWaveId);
        }

        return BuildInspectorDefaultPlan(currentWaveId, defaultInitialEnemyConfigs);
    }

    private WavePlan BuildCsvPlan(WaveNodeData tableWave)
    {
        List<WaveSpawnPlan> initialSpawns = new List<WaveSpawnPlan>();
        if (tableWave.InitialEnemyConfigs != null)
        {
            for (int i = 0; i < tableWave.InitialEnemyConfigs.Count; i++)
            {
                WaveEnemyConfigData config = tableWave.InitialEnemyConfigs[i];
                if (config == null || string.IsNullOrWhiteSpace(config.ChessId))
                {
                    continue;
                }

                AddSpawnIfInside(initialSpawns, WaveSpawnPlan.FromChessId(config.ChessId, config.GridPosition), tableWave.WaveId, "initial enemy");
            }
        }

        WaveSpawnPlan bossSpawn = null;
        List<WaveSpawnPlan> reinforcementPool = new List<WaveSpawnPlan>();
        if (tableWave.HasBoss && tableWave.BossInfo != null)
        {
            if (tableWave.BossInfo.HasBossChessId)
            {
                WaveSpawnPlan candidateBoss = WaveSpawnPlan.FromChessId(tableWave.BossInfo.BossChessId, tableWave.BossInfo.GridPosition);
                if (BoardLayout.IsInsideBattlefield(candidateBoss.GridPosition))
                {
                    bossSpawn = candidateBoss;
                }
                else
                {
                    WarnOutsideBattlefield(tableWave.WaveId, "boss", candidateBoss.GridPosition);
                }
            }

            if (tableWave.BossInfo.SpawnPoolChessIds != null)
            {
                for (int i = 0; i < tableWave.BossInfo.SpawnPoolChessIds.Count; i++)
                {
                    string chessId = tableWave.BossInfo.SpawnPoolChessIds[i];
                    if (!string.IsNullOrWhiteSpace(chessId))
                    {
                        reinforcementPool.Add(WaveSpawnPlan.FromChessId(chessId, BoardLayout.EnemyNestCenter));
                    }
                }
            }
        }

        return new WavePlan(
            tableWave.WaveId,
            WavePlanSource.Csv,
            initialSpawns,
            bossSpawn,
            reinforcementPool,
            CreateTiming(tableWave.BossSpawn));
    }

    private WavePlan BuildInspectorWavePlan(
        string currentWaveId,
        EnemyWaveConfig fallbackWave,
        IReadOnlyList<InitialEnemyConfig> defaultInitialEnemyConfigs)
    {
        List<WaveSpawnPlan> initialSpawns = BuildInspectorInitialSpawns(
            fallbackWave != null && fallbackWave.initialEnemyConfigs != null && fallbackWave.initialEnemyConfigs.Count > 0
                ? fallbackWave.initialEnemyConfigs
                : defaultInitialEnemyConfigs,
            currentWaveId,
            "initial enemy");

        WaveSpawnPlan bossSpawn = null;
        List<WaveSpawnPlan> reinforcementPool = new List<WaveSpawnPlan>();
        if (fallbackWave != null)
        {
            if (fallbackWave.hiveBossPrefab != null)
            {
                WaveSpawnPlan candidateBoss = WaveSpawnPlan
                    .FromPrefab(fallbackWave.hiveBossPrefab, fallbackWave.hiveGridPosition)
                    .WithBossStatOverrides(fallbackWave.hiveMaxHp, fallbackWave.hiveArmor, fallbackWave.hiveThreatValue);

                if (BoardLayout.IsInsideBattlefield(candidateBoss.GridPosition))
                {
                    bossSpawn = candidateBoss;
                }
                else
                {
                    WarnOutsideBattlefield(currentWaveId, "boss", candidateBoss.GridPosition);
                }
            }

            if (fallbackWave.hiveEnemyPool != null)
            {
                for (int i = 0; i < fallbackWave.hiveEnemyPool.Count; i++)
                {
                    GameObject prefab = fallbackWave.hiveEnemyPool[i];
                    if (prefab != null)
                    {
                        reinforcementPool.Add(WaveSpawnPlan.FromPrefab(prefab, BoardLayout.EnemyNestCenter));
                    }
                }
            }
        }

        return new WavePlan(
            currentWaveId,
            WavePlanSource.InspectorWave,
            initialSpawns,
            bossSpawn,
            reinforcementPool,
            fallbackWave != null
                ? new WavePlanTiming(fallbackWave.baseSpawnInterval, fallbackWave.enrageAcceleration, fallbackWave.minSpawnInterval)
                : new WavePlanTiming(6f, 0.05f, 1.2f));
    }

    private WavePlan BuildInspectorDefaultPlan(string currentWaveId, IReadOnlyList<InitialEnemyConfig> defaultInitialEnemyConfigs)
    {
        return new WavePlan(
            currentWaveId,
            WavePlanSource.InspectorDefault,
            BuildInspectorInitialSpawns(defaultInitialEnemyConfigs, currentWaveId, "default initial enemy"),
            null,
            new List<WaveSpawnPlan>(),
            new WavePlanTiming(6f, 0.05f, 1.2f));
    }

    private List<WaveSpawnPlan> BuildInspectorInitialSpawns(
        IReadOnlyList<InitialEnemyConfig> configs,
        string waveId,
        string context)
    {
        List<WaveSpawnPlan> result = new List<WaveSpawnPlan>();
        if (configs == null)
        {
            return result;
        }

        for (int i = 0; i < configs.Count; i++)
        {
            InitialEnemyConfig config = configs[i];
            if (config == null || config.enemyPrefab == null)
            {
                Debug.LogWarning("<color=orange>[Wave Plan]</color> Inspector " + context + " is missing enemyPrefab. Skipped.");
                continue;
            }

            AddSpawnIfInside(result, WaveSpawnPlan.FromPrefab(config.enemyPrefab, config.gridPosition), waveId, context);
        }

        return result;
    }

    private EnemyWaveConfig FindFallbackWave(string waveId, IReadOnlyList<EnemyWaveConfig> fallbackWaveConfigs)
    {
        if (string.IsNullOrWhiteSpace(waveId) || fallbackWaveConfigs == null)
        {
            return null;
        }

        for (int i = 0; i < fallbackWaveConfigs.Count; i++)
        {
            EnemyWaveConfig waveConfig = fallbackWaveConfigs[i];
            if (waveConfig != null && string.Equals(waveConfig.waveId, waveId, StringComparison.OrdinalIgnoreCase))
            {
                return waveConfig;
            }
        }

        return null;
    }

    private WavePlanTiming CreateTiming(BossSpawnData bossSpawn)
    {
        return bossSpawn != null
            ? new WavePlanTiming(bossSpawn.BaseSpawnInterval, bossSpawn.EnrageAcceleration, bossSpawn.MinSpawnInterval)
            : new WavePlanTiming(6f, 0.05f, 1.2f);
    }

    private void AddSpawnIfInside(List<WaveSpawnPlan> result, WaveSpawnPlan spawn, string waveId, string context)
    {
        if (spawn == null || !spawn.HasPayload)
        {
            return;
        }

        if (!BoardLayout.IsInsideBattlefield(spawn.GridPosition))
        {
            WarnOutsideBattlefield(waveId, context, spawn.GridPosition);
            return;
        }

        result.Add(spawn);
    }

    private void WarnMissingTableWaveOnce(string currentWaveId)
    {
        if (warnedMissingTableWave)
        {
            return;
        }

        warnedMissingTableWave = true;
        if (string.IsNullOrWhiteSpace(currentWaveId))
        {
            Debug.LogWarning("<color=orange>[WaveNode.csv]</color> WaveNode.csv has loaded wave rows, so Inspector enemy wave fallbacks are ignored. No current battle wave is selected.");
            return;
        }

        Debug.LogWarning("<color=orange>[WaveNode.csv]</color> WaveNode.csv has loaded wave rows, so it is the only enemy wave data source. Cannot find waveId=" + currentWaveId + "; Inspector enemy wave fallbacks are ignored.");
    }

    private void WarnMissingFallbackWaveOnce(string currentWaveId)
    {
        if (warnedMissingFallbackWave)
        {
            return;
        }

        warnedMissingFallbackWave = true;
        Debug.LogWarning("<color=orange>[Wave Plan]</color> Cannot find Inspector enemy wave config for waveId=" + currentWaveId + ". Default initial enemy configs will be used where possible.");
    }

    private void WarnOutsideBattlefield(string waveId, string context, Vector2Int gridPosition)
    {
        Debug.LogWarning("<color=orange>[Wave Plan]</color> Wave "
            + (string.IsNullOrWhiteSpace(waveId) ? "(no id)" : waveId)
            + " " + context + " position " + gridPosition
            + " is outside the 5x5 battlefield. Skipped.");
    }
}

public sealed class StageTableDatabase
{
    private readonly List<MapNodeData> mapNodes = new List<MapNodeData>();
    private readonly List<WaveNodeData> waveNodes = new List<WaveNodeData>();
    private readonly Dictionary<string, MapNodeData> mapNodeById = new Dictionary<string, MapNodeData>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WaveNodeData> waveNodeById = new Dictionary<string, WaveNodeData>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MapNodeData> MapNodes => mapNodes;
    public IReadOnlyList<WaveNodeData> WaveNodes => waveNodes;
    public bool HasMapNodes => mapNodes.Count > 0;
    public bool HasWaveNodes => waveNodes.Count > 0;

    public void ReplaceMapNodes(IEnumerable<MapNodeData> nodes)
    {
        mapNodes.Clear();
        mapNodeById.Clear();

        if (nodes == null)
        {
            return;
        }

        foreach (MapNodeData node in nodes)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.NodeId))
            {
                continue;
            }

            string key = node.NodeId.Trim();
            node.NodeId = key;
            mapNodeById[key] = node;
        }

        mapNodes.AddRange(mapNodeById.Values);
        mapNodes.Sort(CompareMapNodes);
    }

    public void ReplaceWaveNodes(IEnumerable<WaveNodeData> nodes)
    {
        waveNodes.Clear();
        waveNodeById.Clear();

        if (nodes == null)
        {
            return;
        }

        foreach (WaveNodeData node in nodes)
        {
            if (node == null || string.IsNullOrWhiteSpace(node.WaveId))
            {
                continue;
            }

            string key = node.WaveId.Trim();
            node.WaveId = key;
            waveNodeById[key] = node;
        }

        waveNodes.AddRange(waveNodeById.Values);
        waveNodes.Sort((left, right) => string.Compare(left.WaveId, right.WaveId, StringComparison.OrdinalIgnoreCase));
    }

    public bool TryGetMapNode(string nodeId, out MapNodeData node)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
        {
            node = null;
            return false;
        }

        return mapNodeById.TryGetValue(nodeId.Trim(), out node);
    }

    public bool TryGetWaveNode(string waveId, out WaveNodeData node)
    {
        if (string.IsNullOrWhiteSpace(waveId))
        {
            node = null;
            return false;
        }

        return waveNodeById.TryGetValue(waveId.Trim(), out node);
    }

    private static int CompareMapNodes(MapNodeData left, MapNodeData right)
    {
        int layerCompare = left.LayerIndex.CompareTo(right.LayerIndex);
        if (layerCompare != 0)
        {
            return layerCompare;
        }

        return string.Compare(left.NodeId, right.NodeId, StringComparison.OrdinalIgnoreCase);
    }
}
