using Hangfire;
using Hangfire.Server;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Jobs;

// Thin Hangfire wrappers: retry policy lives here, the work lives in the Application handlers.
// A failed Result throws so Hangfire retries; on the last retry the draft is marked failed instead.

public sealed class StartDailyCarouselJob(StartDailyCarouselHandler handler)
{
    public const int Retries = 2;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RunAsync(PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(ct), context, Retries, e => handler.GiveUpAsync(e, ct));
}

public sealed class RequestHadithApprovalJob(RequestHadithApprovalHandler handler, FailDraftHandler failDraft)
{
    public const int Retries = 3;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RunAsync(Guid draftId, PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(draftId, ct), context, Retries, e => failDraft.HandleAsync(draftId, e.Message, ct));
}

public sealed class CreateStoryboardJob(CreateStoryboardHandler handler, FailDraftHandler failDraft)
{
    public const int Retries = 3;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RunAsync(Guid draftId, PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(draftId, ct), context, Retries, e => failDraft.HandleAsync(draftId, e.Message, ct));
}

public sealed class GenerateAssetsJob(GenerateAssetsHandler handler, FailDraftHandler failDraft)
{
    public const int Retries = 3;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 900)]
    public Task RunAsync(Guid draftId, PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(draftId, ct), context, Retries, e => failDraft.HandleAsync(draftId, e.Message, ct));
}

public sealed class ReviseCarouselJob(ReviseCarouselHandler handler, FailDraftHandler failDraft)
{
    public const int Retries = 3;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RunAsync(Guid draftId, PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(draftId, ct), context, Retries, e => failDraft.HandleAsync(draftId, e.Message, ct));
}

public sealed class PublishCarouselJob(PublishCarouselHandler handler, FailDraftHandler failDraft)
{
    public const int Retries = 5;

    [AutomaticRetry(Attempts = Retries)]
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public Task RunAsync(Guid draftId, PerformContext? context, CancellationToken ct) =>
        JobRunner.RunAsync(() => handler.HandleAsync(draftId, ct), context, Retries, e => failDraft.HandleAsync(draftId, e.Message, ct));
}

public sealed class SweepStuckDraftsJob(SweepStuckDraftsHandler handler)
{
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    public Task RunAsync(CancellationToken ct) => handler.HandleAsync(ct);
}

public sealed class JobFailedException(Error error) : Exception($"{error.Code}: {error.Message}");

internal static class JobRunner
{
    public static async Task RunAsync(Func<Task<Result>> work, PerformContext? context, int retries, Func<Error, Task> onGiveUp)
    {
        var isLastAttempt = (context?.GetJobParameter<int>("RetryCount", allowStale: true) ?? 0) >= retries;

        Result result;
        try
        {
            result = await work();
        }
        catch (Exception e) when (isLastAttempt && e is not OperationCanceledException)
        {
            result = Error.Failure("Job.Exception", e.Message);
        }

        if (result.IsSuccess) return;
        if (isLastAttempt)
        {
            await onGiveUp(result.Error);
            return;
        }

        throw new JobFailedException(result.Error);
    }
}

internal sealed class HangfireJobQueue(IBackgroundJobClient jobs) : IJobQueue
{
    public void EnqueueDailyCarousel() => jobs.Enqueue<StartDailyCarouselJob>(j => j.RunAsync(null, CancellationToken.None));
    public void EnqueueHadithApproval(Guid draftId) => jobs.Enqueue<RequestHadithApprovalJob>(j => j.RunAsync(draftId, null, CancellationToken.None));
    public void EnqueueStoryboard(Guid draftId) => jobs.Enqueue<CreateStoryboardJob>(j => j.RunAsync(draftId, null, CancellationToken.None));
    public void EnqueueGenerateAssets(Guid draftId) => jobs.Enqueue<GenerateAssetsJob>(j => j.RunAsync(draftId, null, CancellationToken.None));
    public void EnqueueRevise(Guid draftId) => jobs.Enqueue<ReviseCarouselJob>(j => j.RunAsync(draftId, null, CancellationToken.None));
    public void EnqueuePublish(Guid draftId) => jobs.Enqueue<PublishCarouselJob>(j => j.RunAsync(draftId, null, CancellationToken.None));
}
