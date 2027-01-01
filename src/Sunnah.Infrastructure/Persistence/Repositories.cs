using Microsoft.EntityFrameworkCore;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Carousels.ValueObjects;

namespace Sunnah.Infrastructure.Persistence;

internal sealed class CarouselDraftRepository(SunnahDbContext db) : ICarouselDraftRepository
{
    private IQueryable<CarouselDraft> Drafts => db.Drafts.Include(d => d.Slides);

    public Task<CarouselDraft?> GetAsync(Guid id, CancellationToken ct) =>
        Drafts.FirstOrDefaultAsync(d => d.Id == id, ct);

    public Task<CarouselDraft?> GetForDateAsync(DateOnly date, CancellationToken ct) =>
        Drafts.FirstOrDefaultAsync(d => d.ScheduledFor == date, ct);

    public Task<CarouselDraft?> GetByApprovalMessageIdAsync(string messageId, CancellationToken ct) =>
        Drafts.FirstOrDefaultAsync(d => d.ApprovalMessageId == messageId, ct);

    public Task<CarouselDraft?> GetLatestPendingAsync(CancellationToken ct) =>
        Drafts.Where(d => d.Status == DraftStatus.PendingApproval)
            .OrderByDescending(d => d.ScheduledFor)
            .FirstOrDefaultAsync(ct);

    public Task<bool> IsHadithUsedAsync(HadithCitation citation, CancellationToken ct)
    {
        var key = citation.Key;
        return db.Drafts.AnyAsync(d => d.HadithKey == key || d.RejectedHadithKeys.Contains(key), ct);
    }

    public async Task<IReadOnlyList<StuckDraft>> GetStuckAsync(DateTimeOffset olderThan, CancellationToken ct) =>
        await db.Drafts
            .Where(d => d.UpdatedAt < olderThan
                && ((d.Status == DraftStatus.PendingHadithApproval && d.ApprovalMessageId == null) // never reached the approver
                    || d.Status == DraftStatus.HadithRejected
                    || d.Status == DraftStatus.Drafting
                    || d.Status == DraftStatus.GeneratingAssets
                    || d.Status == DraftStatus.RevisionRequested
                    || d.Status == DraftStatus.Approved
                    || d.Status == DraftStatus.Publishing))
            .Select(d => new StuckDraft(d.Id, d.Status))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<DraftSummary>> ListRecentAsync(int limit, CancellationToken ct) =>
        await db.Drafts
            .OrderByDescending(d => d.ScheduledFor)
            .Take(limit)
            .Select(d => new DraftSummary(
                d.Id, d.ScheduledFor, d.Status, d.Revision,
                d.Hadith.Citation.CollectionName + " " + d.Hadith.Citation.HadithNumber, d.FailureReason))
            .ToListAsync(ct);

    public void Add(CarouselDraft draft) => db.Drafts.Add(draft);
}

internal sealed class InboundMessageStore(SunnahDbContext db) : IInboundMessageStore
{
    public Task<bool> ExistsAsync(string provider, string providerMessageId, CancellationToken ct) =>
        db.InboundMessages.AnyAsync(m => m.Provider == provider && m.ProviderMessageId == providerMessageId, ct);

    public void Add(InboundMessage message) => db.InboundMessages.Add(message);
}
