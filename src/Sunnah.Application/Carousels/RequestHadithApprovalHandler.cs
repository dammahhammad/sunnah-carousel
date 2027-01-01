using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Asks the approver about the draft's hadith. If they rejected the last one, it is replaced first.</summary>
public sealed class RequestHadithApprovalHandler(
    HadithPicker picker,
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IApprovalChannel approval,
    ILogger<RequestHadithApprovalHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null) return Result.Success();

        if (draft.Status == DraftStatus.HadithRejected)
        {
            var picked = await picker.PickAsync(ct);
            if (picked.IsFailure) return picked;

            draft.ReplaceHadith(picked.Value);
            var replaced = await unitOfWork.CommitAsync(ct); // before sending, so a retry doesn't pick yet another one
            if (replaced.IsFailure) return replaced;
        }

        if (draft.Status != DraftStatus.PendingHadithApproval || draft.ApprovalMessageId is not null) return Result.Success();

        var sent = await approval.SendHadithForApprovalAsync(
            new HadithApprovalRequest(draft.Id, draft.HadithAttempt, draft.Hadith, draft.SlideCount), ct);
        if (sent.IsFailure) return sent;

        draft.MarkHadithSent(sent.Value);
        logger.LogInformation("Draft {DraftId}: asked about {Citation}", draft.Id, draft.Hadith.Citation.Display);
        return await unitOfWork.CommitAsync(ct);
    }
}
