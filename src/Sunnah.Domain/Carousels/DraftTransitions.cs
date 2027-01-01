using System.Collections.Frozen;

namespace Sunnah.Domain.Carousels;

/// <summary>The only allowed status changes. Anything not listed throws <see cref="InvalidDraftTransitionException"/>.</summary>
public static class DraftTransitions
{
    private static readonly FrozenDictionary<DraftStatus, DraftStatus[]> Allowed = new Dictionary<DraftStatus, DraftStatus[]>
    {
        [DraftStatus.PendingHadithApproval] = [DraftStatus.Drafting, DraftStatus.HadithRejected, DraftStatus.Failed],
        [DraftStatus.HadithRejected] = [DraftStatus.PendingHadithApproval, DraftStatus.Failed],
        [DraftStatus.Drafting] = [DraftStatus.GeneratingAssets, DraftStatus.Failed],
        [DraftStatus.GeneratingAssets] = [DraftStatus.PendingApproval, DraftStatus.Failed],
        [DraftStatus.PendingApproval] = [DraftStatus.Approved, DraftStatus.Rejected, DraftStatus.RevisionRequested],
        [DraftStatus.RevisionRequested] = [DraftStatus.GeneratingAssets, DraftStatus.Failed],
        [DraftStatus.Approved] = [DraftStatus.Publishing],
        [DraftStatus.Publishing] = [DraftStatus.Published, DraftStatus.Failed],
        [DraftStatus.Published] = [],
        [DraftStatus.Rejected] = [],
        [DraftStatus.Failed] = [],
    }.ToFrozenDictionary();

    public static bool IsAllowed(DraftStatus from, DraftStatus to) =>
        Allowed.TryGetValue(from, out var next) && next.Contains(to);

    public static bool IsTerminal(DraftStatus status) => Allowed[status].Length == 0;
}
