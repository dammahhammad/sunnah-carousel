using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>Daily step 1: pick an unused hadith and create today's draft. The approver is asked about it next.</summary>
public sealed class StartDailyCarouselHandler(
    HadithPicker picker,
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
        if (await drafts.GetForDateAsync(today, ct) is not null) return Result.Success(); // its own jobs and the sweeper carry it on

        var picked = await picker.PickAsync(ct);
        if (picked.IsFailure)
        {
            if (picked.Error.Code != CarouselErrors.NoSuitableHadithCode) return picked;

            await approval.SendNoticeAsync(Notices.Failed(today, picked.Error.Message), ct);
            return Result.Success(); // retrying the same minute won't find one either
        }

        var draft = CarouselDraft.Create(today, picked.Value, settings.ToStyleProfile());
        drafts.Add(draft);
        var created = await unitOfWork.CommitAsync(ct);
        if (created.IsFailure)
        {
            // Another run created today's draft (or took this hadith) first.
            return created.Error.Code == PersistenceErrors.UniqueViolationCode ? Result.Success() : created;
        }

        jobs.EnqueueHadithApproval(draft.Id);
        logger.LogInformation("Draft {DraftId} created with {Citation}", draft.Id, draft.Hadith.Citation.Display);
        return Result.Success();
    }

    /// <summary>Called when the job has used up its retries. There is no draft yet, so this only tells the approver why.</summary>
    public async Task GiveUpAsync(Error error, CancellationToken ct)
    {
        var today = options.Value.Today(time);
        logger.LogError("The daily run for {Date} failed: {Reason}", today, error.Message);
        await approval.SendNoticeAsync(Notices.Failed(today, error.Message), ct);
    }
}
