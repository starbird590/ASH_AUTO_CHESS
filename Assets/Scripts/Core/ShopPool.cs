using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Public shop-pool ledger: owns card stock, draw odds, held-card release, and return-to-pool rules.
/// </summary>
public sealed class ShopPool
{
    private readonly List<string> unitIds = new List<string>();
    private readonly Dictionary<string, int> remainingCounts = new Dictionary<string, int>();
    private readonly Dictionary<string, UnitLogicDataSO> unitDataByChessId = new Dictionary<string, UnitLogicDataSO>();
    private readonly ShopManagerDataSO shopManagerData;
    private readonly int maxShopLevel;

    public ShopPool(ShopManagerDataSO shopManagerData, int maxShopLevel)
    {
        this.shopManagerData = shopManagerData;
        this.maxShopLevel = Mathf.Max(1, maxShopLevel);
    }

    public IReadOnlyList<string> UnitIds => unitIds;
    public IReadOnlyDictionary<string, int> RemainingCounts => remainingCounts;

    public void Build(IEnumerable<UnitLogicDataSO> allUnitData)
    {
        unitIds.Clear();
        remainingCounts.Clear();
        unitDataByChessId.Clear();

        if (allUnitData == null)
        {
            return;
        }

        HashSet<string> seenChessIds = new HashSet<string>();
        foreach (UnitLogicDataSO unitData in allUnitData)
        {
            if (unitData == null)
            {
                continue;
            }

            string chessId = unitData.chessId;
            if (string.IsNullOrEmpty(chessId))
            {
                chessId = unitData.name;
            }

            if (unitData.faction != 0
                || unitData.unitTier != 1
                || unitData.unitPrice <= 0
                || !unitData.isShopRecruitable
                || !seenChessIds.Add(chessId))
            {
                continue;
            }

            unitIds.Add(chessId);
            remainingCounts[chessId] = GetInitialCardCount(unitData.unitRare);
            unitDataByChessId[chessId] = unitData;
        }
    }

    public bool TryGetUnitData(string chessId, out UnitLogicDataSO unitData)
    {
        if (string.IsNullOrEmpty(chessId))
        {
            unitData = null;
            return false;
        }

        return unitDataByChessId.TryGetValue(chessId, out unitData);
    }

    public bool ContainsUnit(string chessId)
    {
        return !string.IsNullOrEmpty(chessId) && remainingCounts.ContainsKey(chessId);
    }

    public bool TryDrawUnit(string chessId)
    {
        if (string.IsNullOrEmpty(chessId))
        {
            return false;
        }

        int remainingCount;
        if (!remainingCounts.TryGetValue(chessId, out remainingCount) || remainingCount <= 0)
        {
            return false;
        }

        remainingCounts[chessId] = remainingCount - 1;
        return true;
    }

    public void ReturnUnitToPool(string chessId)
    {
        if (string.IsNullOrEmpty(chessId))
        {
            return;
        }

        int remainingCount;
        remainingCounts.TryGetValue(chessId, out remainingCount);
        remainingCounts[chessId] = Mathf.Max(0, remainingCount) + 1;
    }

    public int GetRemainingCount(string chessId)
    {
        int remainingCount;
        return remainingCounts.TryGetValue(chessId, out remainingCount) ? remainingCount : 0;
    }

    public ShopPoolDrawResult DrawForShopLevel(IReadOnlyList<int> targetSlots, int shopLevel, HashSet<string> refreshBlacklist)
    {
        ShopPoolDrawResult result = new ShopPoolDrawResult();
        if (targetSlots == null || targetSlots.Count == 0)
        {
            return result;
        }

        List<int> unresolvedSlots = new List<int>(targetSlots);
        while (unresolvedSlots.Count > 0 && HasAnyAvailableCard())
        {
            bool drewAnyCard = false;
            for (int i = unresolvedSlots.Count - 1; i >= 0; i--)
            {
                string chessId = DrawHeldCardForShopLevel(shopLevel, refreshBlacklist);
                if (string.IsNullOrEmpty(chessId))
                {
                    continue;
                }

                result.Assign(unresolvedSlots[i], chessId);
                unresolvedSlots.RemoveAt(i);
                drewAnyCard = true;
            }

            if (drewAnyCard)
            {
                continue;
            }

            for (int i = unresolvedSlots.Count - 1; i >= 0 && HasAnyAvailableCard(); i--)
            {
                string chessId = DrawAnyAvailableHeldCard(refreshBlacklist);
                if (string.IsNullOrEmpty(chessId))
                {
                    break;
                }

                result.Assign(unresolvedSlots[i], chessId);
                unresolvedSlots.RemoveAt(i);
            }

            break;
        }

        for (int i = 0; i < unresolvedSlots.Count; i++)
        {
            result.LeaveEmpty(unresolvedSlots[i]);
        }

        return result;
    }

    private int GetInitialCardCount(int unitRare)
    {
        return shopManagerData != null ? shopManagerData.GetCardCountOrDefault(unitRare, 0) : 0;
    }

    private string DrawHeldCardForShopLevel(int shopLevel, HashSet<string> refreshBlacklist)
    {
        int targetRare = RollTier(shopLevel);
        for (int rare = targetRare; rare >= 1; rare--)
        {
            string chessId;
            if (TryDrawCandidateByRare(rare, refreshBlacklist, out chessId)
                || TryDrawCandidateByRare(rare, null, out chessId))
            {
                return chessId;
            }
        }

        return string.Empty;
    }

    private string DrawAnyAvailableHeldCard(HashSet<string> refreshBlacklist)
    {
        string chessId;
        if (TryDrawAnyCandidate(refreshBlacklist, out chessId)
            || TryDrawAnyCandidate(null, out chessId))
        {
            return chessId;
        }

        return string.Empty;
    }

    private bool TryDrawCandidateByRare(int targetRare, HashSet<string> refreshBlacklist, out string chessId)
    {
        chessId = string.Empty;
        List<string> candidates = GetCandidatesByRare(targetRare, refreshBlacklist);
        return TryDrawRandomCandidate(candidates, out chessId);
    }

    private bool TryDrawAnyCandidate(HashSet<string> refreshBlacklist, out string chessId)
    {
        chessId = string.Empty;
        List<string> candidates = GetAvailableCandidates(refreshBlacklist);
        return TryDrawRandomCandidate(candidates, out chessId);
    }

    private bool TryDrawRandomCandidate(List<string> candidates, out string chessId)
    {
        chessId = string.Empty;
        if (candidates == null || candidates.Count == 0)
        {
            return false;
        }

        int randomIndex = UnityEngine.Random.Range(0, candidates.Count);
        string candidateChessId = candidates[randomIndex];
        if (!TryDrawUnit(candidateChessId))
        {
            return false;
        }

        chessId = candidateChessId;
        return true;
    }

    private int RollTier(int shopLevel)
    {
        ShopProbabilityConfig config = GetProbabilityConfigForLevel(shopLevel);
        if (config == null)
        {
            Debug.LogWarning("<color=orange>[概率警告]</color> 找不到当前商店等级的 ShopProbability.csv 配置，默认抽 1 费卡。");
            return 1;
        }

        float tier1 = Mathf.Max(0f, config.weightT1);
        float tier2 = Mathf.Max(0f, config.weightT2);
        float tier3 = Mathf.Max(0f, config.weightT3);
        float tier4 = Mathf.Max(0f, config.weightT4);
        float tier5 = Mathf.Max(0f, config.weightT5);
        float total = tier1 + tier2 + tier3 + tier4 + tier5;

        if (total <= 0f)
        {
            Debug.LogWarning("<color=orange>[概率警告]</color> 当前等级权重总和为 0，默认抽取 1 费卡。");
            return 1;
        }

        float roll = UnityEngine.Random.Range(0f, total);
        if (roll < tier1)
        {
            return 1;
        }

        if (roll < tier1 + tier2)
        {
            return 2;
        }

        if (roll < tier1 + tier2 + tier3)
        {
            return 3;
        }

        if (roll < tier1 + tier2 + tier3 + tier4)
        {
            return 4;
        }

        return 5;
    }

    private ShopProbabilityConfig GetProbabilityConfigForLevel(int shopLevel)
    {
        if (shopManagerData == null)
        {
            return null;
        }

        ShopProbabilityConfig config;
        int currentShopLevel = Mathf.Clamp(shopLevel, 1, maxShopLevel);
        return shopManagerData.TryGetProbabilityConfig(currentShopLevel, out config) ? config : null;
    }

    private List<string> GetCandidatesByRare(int targetRare, HashSet<string> refreshBlacklist)
    {
        List<string> candidates = new List<string>();
        for (int i = 0; i < unitIds.Count; i++)
        {
            string chessId = unitIds[i];
            UnitLogicDataSO unitData;
            if (string.IsNullOrEmpty(chessId)
                || !unitDataByChessId.TryGetValue(chessId, out unitData)
                || unitData == null
                || unitData.unitRare != targetRare
                || IsRefreshBlacklisted(chessId, refreshBlacklist)
                || GetRemainingCount(chessId) <= 0)
            {
                continue;
            }

            candidates.Add(chessId);
        }

        return candidates;
    }

    private List<string> GetAvailableCandidates(HashSet<string> refreshBlacklist)
    {
        List<string> candidates = new List<string>();
        for (int i = 0; i < unitIds.Count; i++)
        {
            string chessId = unitIds[i];
            if (string.IsNullOrEmpty(chessId)
                || !unitDataByChessId.ContainsKey(chessId)
                || IsRefreshBlacklisted(chessId, refreshBlacklist)
                || GetRemainingCount(chessId) <= 0)
            {
                continue;
            }

            candidates.Add(chessId);
        }

        return candidates;
    }

    private bool HasAnyAvailableCard()
    {
        for (int i = 0; i < unitIds.Count; i++)
        {
            string chessId = unitIds[i];
            if (!string.IsNullOrEmpty(chessId)
                && unitDataByChessId.ContainsKey(chessId)
                && GetRemainingCount(chessId) > 0)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsRefreshBlacklisted(string chessId, HashSet<string> refreshBlacklist)
    {
        return refreshBlacklist != null && refreshBlacklist.Contains(chessId);
    }
}

public sealed class ShopPoolDrawResult
{
    private readonly Dictionary<int, string> drawnCardsBySlot = new Dictionary<int, string>();
    private readonly List<int> emptySlots = new List<int>();

    public IReadOnlyDictionary<int, string> DrawnCardsBySlot => drawnCardsBySlot;
    public IReadOnlyList<int> EmptySlots => emptySlots;

    internal void Assign(int slotIndex, string chessId)
    {
        drawnCardsBySlot[slotIndex] = chessId;
    }

    internal void LeaveEmpty(int slotIndex)
    {
        if (!drawnCardsBySlot.ContainsKey(slotIndex))
        {
            emptySlots.Add(slotIndex);
        }
    }
}
