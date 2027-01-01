using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Abstractions;

public interface ICarouselDraftRepository
{
    /// <summary>Loads the draft with its slides (ordered by index) and revision requests.</summary>
    Task<CarouselDraft?> GetAsync(Guid id, CancellationToken ct);

    Task<CarouselDraft?> GetForDateAsync(DateOnly date, CancellationToken ct);
    Task<CarouselDraft?> GetByApprovalMessageIdAsync(string messageId, CancellationToken ct);
    Task<CarouselDraft?> GetLatestPendingAsync(CancellationToken ct);
    /// <summary>Whether any draft has this hadith, or had it and the approver rejected it.</summary>
    Task<bool> IsHadithUsedAsync(HadithCitation citation, CancellationToken ct);

    /// <summary>
    /// Drafts that wait for a job, not for the approver, and haven't changed since <paramref name="olderThan"/>.
    /// </summary>
    Task<IReadOnlyList<StuckDraft>> GetStuckAsync(DateTimeOffset olderThan, CancellationToken ct);

    /// <summary>The latest drafts by date, newest first, without loading their slides.</summary>
    Task<IReadOnlyList<DraftSummary>> ListRecentAsync(int limit, CancellationToken ct);

    void Add(CarouselDraft draft);
}

public sealed record StuckDraft(Guid Id, DraftStatus Status);

public sealed record DraftSummary(
    Guid Id, DateOnly ScheduledFor, DraftStatus Status, int Revision, string Citation, string? FailureReason);

/// <summary>Inbox of processed approval updates. Its primary key makes reprocessing a redelivered update impossible.</summary>
public interface IInboundMessageStore
{
    Task<bool> ExistsAsync(string provider, string providerMessageId, CancellationToken ct);
    void Add(InboundMessage message);
}

public sealed class InboundMessage
{
    private InboundMessage() { } // EF

    public InboundMessage(string provider, string providerMessageId, Guid? draftId, string kind, string payload, DateTimeOffset receivedAt)
    {
        Provider = provider;
        ProviderMessageId = providerMessageId;
        DraftId = draftId;
        Kind = kind;
        Payload = payload;
        ReceivedAt = receivedAt;
    }

    public string Provider { get; private set; } = string.Empty;
    public string ProviderMessageId { get; private set; } = string.Empty;
    public Guid? DraftId { get; private set; }
    public string Kind { get; private set; } = string.Empty;

    /// <summary>JSON of the command, kept for auditing.</summary>
    public string Payload { get; private set; } = "{}";

    public DateTimeOffset ReceivedAt { get; private set; }
}

public interface IUnitOfWork
{
    /// <summary>Saves all changes in one transaction. Unique and concurrency violations come back as errors, not exceptions.</summary>
    Task<Result> CommitAsync(CancellationToken ct);
}

public static class PersistenceErrors
{
    public const string UniqueViolationCode = "Db.UniqueViolation";
    public const string ConcurrencyCode = "Db.Concurrency";

    public static Error UniqueViolation(string? constraint) =>
        Error.Conflict(UniqueViolationCode, $"A unique constraint was violated ({constraint ?? "unknown"}).");

    public static readonly Error Concurrency =
        Error.Conflict(ConcurrencyCode, "The record was changed by someone else; reload and retry.");
}

public interface IJobQueue
{
    void EnqueueDailyCarousel();

    /// <summary>Sends the draft's hadith to the approver, first replacing it if it was rejected.</summary>
    void EnqueueHadithApproval(Guid draftId);

    void EnqueueStoryboard(Guid draftId);
    void EnqueueGenerateAssets(Guid draftId);
    void EnqueueRevise(Guid draftId);
    void EnqueuePublish(Guid draftId);
}
