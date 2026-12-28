using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Daily step 1: pick an unused hadith, create today's draft and storyboard it.</summary>
public sealed class StartDailyCarouselHandler(
    IHadithProvider hadiths,
    IStoryboardGenerator storyboards,
    ICarouselDraftRepository drafts,
    IUnitOfWork unitOfWork,
    IJobQueue jobs,
    IApprovalChannel approval,
    IOptions<CarouselOptions> options,
    TimeProvider time,
    ILogger<StartDailyCarouselHandler> logger)
{
    public async Task<Result> HandleAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var today = settings.Today(time);

        var draft = await drafts.GetForDateAsync(today, ct);
        if (draft is null)
        {
            var picked = await PickHadithAsync(settings.MaxHadithAttempts, ct);
            if (picked.IsFailure) return picked.Error;

            if (picked.Value is not { } hadith)
            {
                logger.LogError("No suitable hadith after {Attempts} attempts for {Date}", settings.MaxHadithAttempts, today);
                await approval.SendNoticeAsync(Notices.NoHadith(settings.MaxHadithAttempts), ct);
                return Result.Success(); // retrying the same minute won't find one either
            }

            draft = CarouselDraft.Create(today, hadith, settings.ToStyleProfile());
            drafts.Add(draft);
            var created = await unitOfWork.CommitAsync(ct);
            if (created.IsFailure)
            {
                // Another run created today's draft (or took this hadith) first.
                if (created.Error.Code == PersistenceErrors.UniqueViolationCode) return Result.Success();
                return created;
            }
        }
        else if (draft.Status != DraftStatus.Drafting)
        {
            return Result.Success(); // already past this step
        }

        // A failure here is retried by the job, which calls GiveUpAsync when its retries run out.
        var storyboard = await storyboards.CreateAsync(draft.Hadith, draft.Style, ct);
        if (storyboard.IsFailure) return storyboard;

        var applied = draft.ApplyStoryboard(storyboard.Value, settings.ToUserTags());
        if (applied.IsFailure) return applied;

        var saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure) return saved;

        jobs.EnqueueGenerateAssets(draft.Id);
        logger.LogInformation("Draft {DraftId} storyboarded with {Citation}", draft.Id, draft.Hadith.Citation.Display);
        return Result.Success();
    }

    /// <summary>Called when the job has used up its retries: fails today's draft if there is one, and tells the approver why.</summary>
    public async Task GiveUpAsync(Error error, CancellationToken ct)
    {
        var today = options.Value.Today(time);
        logger.LogError("The daily run for {Date} failed: {Reason}", today, error.Message);

        var draft = await drafts.GetForDateAsync(today, ct);
        if (draft is { Status: DraftStatus.Drafting })
        {
            draft.Fail(error.Message);
            await unitOfWork.CommitAsync(ct); // if this fails, the sweeper picks the draft up
        }

        await approval.SendNoticeAsync(Notices.Failed(today, error.Message), ct);
    }

    /// <summary>A usable hadith, or null if none of the candidates fit. An error means the provider itself isn't working.</summary>
    private async Task<Result<Hadith?>> PickHadithAsync(int attempts, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            var candidate = await hadiths.GetRandomAsync(ct);
            if (candidate.IsFailure)
            {
                // Only an unsuitable hadith is worth another try; an outage or a refused key would fail every time.
                if (candidate.Error.Type != ErrorType.Validation) return candidate.Error;

                logger.LogInformation("Hadith candidate skipped: {Reason}", candidate.Error.Message);
                continue;
            }

            if (await drafts.IsHadithUsedAsync(candidate.Value.Citation, ct)) continue;
            return candidate.Value;
        }

        return Result.Success<Hadith?>(null);
    }
}
