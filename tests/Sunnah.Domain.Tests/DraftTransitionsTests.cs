using Sunnah.Domain.Carousels;

namespace Sunnah.Domain.Tests;

public class DraftTransitionsTests
{
    // Written out independently of the implementation's table, from docs/spec.md.
    private static readonly HashSet<(DraftStatus From, DraftStatus To)> Expected =
    [
        (DraftStatus.PendingHadithApproval, DraftStatus.Drafting),
        (DraftStatus.PendingHadithApproval, DraftStatus.HadithRejected),
        (DraftStatus.PendingHadithApproval, DraftStatus.Failed),
        (DraftStatus.HadithRejected, DraftStatus.PendingHadithApproval),
        (DraftStatus.HadithRejected, DraftStatus.Failed),
        (DraftStatus.Drafting, DraftStatus.GeneratingAssets),
        (DraftStatus.Drafting, DraftStatus.Failed),
        (DraftStatus.GeneratingAssets, DraftStatus.PendingApproval),
        (DraftStatus.GeneratingAssets, DraftStatus.Failed),
        (DraftStatus.PendingApproval, DraftStatus.Approved),
        (DraftStatus.PendingApproval, DraftStatus.Rejected),
        (DraftStatus.PendingApproval, DraftStatus.RevisionRequested),
        (DraftStatus.RevisionRequested, DraftStatus.GeneratingAssets),
        (DraftStatus.RevisionRequested, DraftStatus.Failed),
        (DraftStatus.Approved, DraftStatus.Publishing),
        (DraftStatus.Publishing, DraftStatus.Published),
        (DraftStatus.Publishing, DraftStatus.Failed),
    ];

    public static TheoryData<DraftStatus, DraftStatus> AllPairs()
    {
        var data = new TheoryData<DraftStatus, DraftStatus>();
        foreach (var from in Enum.GetValues<DraftStatus>())
        foreach (var to in Enum.GetValues<DraftStatus>())
            data.Add(from, to);
        return data;
    }

    [Theory]
    [MemberData(nameof(AllPairs))]
    public void Only_the_designed_transitions_are_allowed(DraftStatus from, DraftStatus to) =>
        DraftTransitions.IsAllowed(from, to).Should().Be(Expected.Contains((from, to)));

    [Theory]
    [InlineData(DraftStatus.Published)]
    [InlineData(DraftStatus.Rejected)]
    [InlineData(DraftStatus.Failed)]
    public void End_states_are_terminal(DraftStatus status) => DraftTransitions.IsTerminal(status).Should().BeTrue();
}
