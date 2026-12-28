using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Marks a draft failed after its job has used up its retries, and tells the approver.</summary>
public sealed class FailDraftHandler(
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IApprovalChannel approval,
    ILogger<FailDraftHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, string reason, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null || !draft.CanFail) return Result.Success();

        draft.Fail(reason);
        var saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure) return saved;

        logger.LogError("Draft {DraftId} failed: {Reason}", draftId, reason);
        await approval.SendNoticeAsync(Notices.Failed(draft.ScheduledFor, reason), ct);
        return Result.Success();
    }
}
