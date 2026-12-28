using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>
/// Publishes an approved draft at most once. Buffer has no idempotency key, so the attempt is recorded before the
/// call; if a later run finds an attempt with no post id, it fails the draft instead of risking a second post.
/// </summary>
public sealed class PublishCarouselHandler(
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    ISocialPublisher publisher,
    IObjectStorage storage,
    IApprovalChannel approval,
    IOptions<CarouselOptions> options,
    TimeProvider time,
    ILogger<PublishCarouselHandler> logger)
{
    public async Task<Result> HandleAsync(Guid draftId, CancellationToken ct)
    {
        var draft = await drafts.GetAsync(draftId, ct);
        if (draft is null || draft.ExternalPostId is not null) return Result.Success();

        if (draft.Status == DraftStatus.Approved)
        {
            draft.BeginPublishing();
            var begun = await unitOfWork.CommitAsync(ct);
            if (begun.IsFailure) return begun;
        }

        if (draft.Status != DraftStatus.Publishing) return Result.Success();

        if (draft.PublishRequestedAt is not null)
            return await FailAsync(draft, "An earlier publish attempt may already have created the Buffer post. Check Buffer and post manually if it's missing.", ct);

        draft.MarkPublishRequested(time.GetUtcNow());
        var marked = await unitOfWork.CommitAsync(ct);
        if (marked.IsFailure) return marked;

        var ttl = options.Value.AssetUrlTtl;
        var request = new PublishRequest(
            draft.Id,
            draft.Caption!.Text,
            draft.OrderedSlides.Select(s => new PublishAsset(storage.GetReadUrl(s.RenderedKey!, ttl), s.AltText, s.UserTags)).ToList());

        var published = await publisher.PublishAsync(request, ct);
        if (published.IsSuccess)
        {
            draft.MarkPublished(published.Value);
            var saved = await unitOfWork.CommitAsync(ct);
            if (saved.IsFailure) return saved; // the retry will hit the guard above and ask for a manual check
            logger.LogInformation("Draft {DraftId} published as Buffer post {PostId}", draft.Id, published.Value);
            await approval.SendNoticeAsync(Notices.Published(draft.Hadith.Citation.Display), ct);
            return Result.Success();
        }

        if (published.Error.Code == PublishErrors.NotCreatedCode)
        {
            // Definitely not posted, so clear the marker and let the job retry.
            draft.ClearPublishRequest();
            await unitOfWork.CommitAsync(ct);
            return published;
        }

        return await FailAsync(draft, $"Buffer's answer was lost ({published.Error.Message}), so the post may or may not exist. Check Buffer.", ct);
    }

    private async Task<Result> FailAsync(CarouselDraft draft, string reason, CancellationToken ct)
    {
        logger.LogError("Draft {DraftId} publish failed: {Reason}", draft.Id, reason);
        draft.Fail(reason);
        var saved = await unitOfWork.CommitAsync(ct);
        await approval.SendNoticeAsync(Notices.Failed(draft.ScheduledFor, reason), ct);
        return saved;
    }
}
