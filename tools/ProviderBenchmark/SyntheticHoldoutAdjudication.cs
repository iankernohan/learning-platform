using System.Text.RegularExpressions;

namespace ProviderBenchmark;

public enum HoldoutVerdict
{
    Supported,
    Unsupported,
    Ambiguous
}

// Judgments reference opaque item IDs only. No source, request or response text,
// provider name or arm label belongs here; those stay in the (separately approved)
// protected synthetic-only review mechanism.
public sealed record HoldoutJudgment(string ItemId, string ReviewerId, HoldoutVerdict Verdict);

public enum HoldoutResolution
{
    Agreed,
    ResolvedByTiebreak,
    Unresolved
}

public sealed record HoldoutAdjudicatedItem(
    string ItemId,
    HoldoutResolution Resolution,
    HoldoutVerdict? FinalVerdict);

public sealed record HoldoutAdjudicationReport(
    IReadOnlyList<HoldoutAdjudicatedItem> Items,
    int Agreed,
    int ResolvedByTiebreak,
    int Unresolved,
    double RawAgreement);

public sealed class HoldoutAdjudicationException(string message) : Exception(message);

public static partial class SyntheticHoldoutAdjudication
{
    // Two distinct primary reviewers judge every item independently. A disagreement
    // needs a third reviewer; a third verdict that matches neither primary leaves the
    // item Unresolved (reported, never forced into Supported or Unsupported).
    public static HoldoutAdjudicationReport Resolve(
        IReadOnlyCollection<HoldoutJudgment> primary,
        IReadOnlyCollection<HoldoutJudgment> tiebreaks)
    {
        var items = new List<HoldoutAdjudicatedItem>();
        var tiebreakByItem = Group(tiebreaks, 1);
        foreach (var (itemId, judgments) in Group(primary, 2).OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var verdicts = judgments.Select(judgment => judgment.Verdict).ToArray();
            if (verdicts[0] == verdicts[1])
            {
                items.Add(new(itemId, HoldoutResolution.Agreed, verdicts[0]));
                continue;
            }

            if (!tiebreakByItem.TryGetValue(itemId, out var third) ||
                judgments.Any(judgment => judgment.ReviewerId == third[0].ReviewerId))
            {
                items.Add(new(itemId, HoldoutResolution.Unresolved, null));
                continue;
            }

            items.Add(verdicts.Contains(third[0].Verdict)
                ? new(itemId, HoldoutResolution.ResolvedByTiebreak, third[0].Verdict)
                : new(itemId, HoldoutResolution.Unresolved, null));
        }

        if (tiebreakByItem.Keys.Any(id => items.All(item => item.ItemId != id)))
        {
            throw new HoldoutAdjudicationException("A tiebreak references an item with no primary judgments.");
        }

        var agreed = items.Count(item => item.Resolution == HoldoutResolution.Agreed);
        return new HoldoutAdjudicationReport(
            items,
            agreed,
            items.Count(item => item.Resolution == HoldoutResolution.ResolvedByTiebreak),
            items.Count(item => item.Resolution == HoldoutResolution.Unresolved),
            items.Count == 0 ? 0 : (double)agreed / items.Count);
    }

    private static Dictionary<string, List<HoldoutJudgment>> Group(
        IReadOnlyCollection<HoldoutJudgment> judgments,
        int expectedPerItem)
    {
        var grouped = new Dictionary<string, List<HoldoutJudgment>>(StringComparer.Ordinal);
        foreach (var judgment in judgments)
        {
            if (!OpaqueId().IsMatch(judgment.ItemId) ||
                string.IsNullOrWhiteSpace(judgment.ReviewerId) ||
                !Enum.IsDefined(judgment.Verdict))
            {
                throw new HoldoutAdjudicationException("Judgments must use opaque item IDs and named reviewers.");
            }

            if (!grouped.TryAdd(judgment.ItemId, [judgment]))
            {
                grouped[judgment.ItemId].Add(judgment);
            }
        }

        if (grouped.Values.Any(list =>
                list.Count != expectedPerItem ||
                list.Select(judgment => judgment.ReviewerId).Distinct(StringComparer.Ordinal).Count() != list.Count))
        {
            throw new HoldoutAdjudicationException(
                "Each item needs the expected number of judgments from distinct reviewers.");
        }

        return grouped;
    }

    [GeneratedRegex("^item-[0-9a-f]{12}$")]
    private static partial Regex OpaqueId();
}
