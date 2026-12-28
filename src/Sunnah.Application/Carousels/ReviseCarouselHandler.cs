using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Applies the approver's free-text feedback, then hands back to asset generation.</summary>
public sealed class ReviseCarouselHandler(
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IStoryboardGenerator storyboards,
    IJobQueue jobs,
    ILogger<ReviseCarouselHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null || draft.Status != DraftStatus.RevisionRequested) return Result.Success();

        var feedback = draft.LatestFeedback ?? string.Empty;
        var revised = await storyboards.ReviseAsync(draft.Hadith, draft.CurrentStoryboard(), feedback, draft.Style, ct);
        if (revised.IsFailure) return revised;

        var applied = draft.ApplyRevision(revised.Value);
        if (applied.IsFailure) return applied;

        var saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure) return saved;

        jobs.EnqueueGenerateAssets(draft.Id);
        logger.LogInformation("Draft {DraftId} revised to revision {Revision}", draft.Id, draft.Revision);
        return Result.Success();
    }
}
