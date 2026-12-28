using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>
/// Re-enqueues work for drafts that stopped moving, which covers a commit that succeeded while the enqueue after it
/// was lost. Every job re-checks the draft's status, so an extra enqueue is harmless.
/// </summary>
public sealed class SweepStuckDraftsHandler(
    ICarouselDraftRepository drafts,
    IJobQueue jobs,
    FailDraftHandler failDraft,
    TimeProvider time,
    ILogger<SweepStuckDraftsHandler> logger)
{
    public static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(30);

    public async Task<Result> HandleAsync(CancellationToken ct)
    {
        foreach (var draft in await drafts.GetStuckAsync(time.GetUtcNow() - StuckAfter, ct))
        {
            logger.LogWarning("Draft {DraftId} stuck in {Status}; resuming", draft.Id, draft.Status);
            switch (draft.Status)
            {
                case DraftStatus.Drafting:
                    await failDraft.HandleAsync(draft.Id, "It never got past storyboarding.", ct);
                    break;
                case DraftStatus.GeneratingAssets:
                    jobs.EnqueueGenerateAssets(draft.Id);
                    break;
                case DraftStatus.RevisionRequested:
                    jobs.EnqueueRevise(draft.Id);
                    break;
                case DraftStatus.Approved:
                case DraftStatus.Publishing:
                    jobs.EnqueuePublish(draft.Id);
                    break;
            }
        }

        return Result.Success();
    }
}
