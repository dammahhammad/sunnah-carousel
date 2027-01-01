using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>
/// Accept or reject a hadith, or approve, reject or revise a preview, from a reply. The inbox row and the draft change commit together, so a redelivered
/// update is either skipped or, if the first try rolled back, processed cleanly once.
/// </summary>
public sealed class ProcessApprovalReplyHandler(
    ICarouselDraftRepository drafts,
    IInboundMessageStore inbox,
    IUnitOfWork unitOfWork,
    IJobQueue jobs,
    IApprovalChannel approval,
    TimeProvider time,
    ILogger<ProcessApprovalReplyHandler> logger)
{
    public async Task<Result> HandleAsync(ProcessApprovalReplyCommand command, CancellationToken ct)
    {
        if (await inbox.ExistsAsync(command.Provider, command.ProviderMessageId, ct))
        {
            logger.LogInformation("Skipping redelivered {Provider} update {MessageId}", command.Provider, command.ProviderMessageId);
            return Result.Success();
        }

        var outcome = command.Kind == ReplyKind.Button
            ? await HandleButtonAsync(command, ct)
            : await HandleTextAsync(command, ct);

        inbox.Add(new InboundMessage(
            command.Provider, command.ProviderMessageId, outcome.DraftId, command.Kind.ToString(),
            JsonSerializer.Serialize(command), command.ReceivedAt));

        var saved = await unitOfWork.CommitAsync(ct);
        if (saved.IsFailure)
        {
            // A unique violation means a concurrent delivery of the same update won; anything else is retried.
            return saved.Error.Code == PersistenceErrors.UniqueViolationCode ? Result.Success() : saved;
        }

        outcome.AfterCommit?.Invoke();
        await approval.SendNoticeAsync(outcome.Notice, ct);
        return Result.Success();
    }

    private async Task<ReplyOutcome> HandleButtonAsync(ProcessApprovalReplyCommand command, CancellationToken ct)
    {
        if (!ApprovalPayload.TryParse(command.ButtonPayload, out var payload)) return new(null, Notices.UnknownButton);

        var draft = await drafts.GetAsync(payload.DraftId, ct);
        if (draft is null) return new(null, Notices.UnknownButton);

        (Result Decision, string Notice, Action? AfterCommit) tap = payload.Action switch
        {
            ApprovalAction.AcceptHadith => (draft.AcceptHadith(payload.Version), Notices.HadithAccepted, () => jobs.EnqueueStoryboard(draft.Id)),
            ApprovalAction.RejectHadith => (draft.RejectHadith(payload.Version), Notices.HadithRejected, () => jobs.EnqueueHadithApproval(draft.Id)),
            ApprovalAction.Approve => (draft.Approve(payload.Version), Notices.Approved, () => jobs.EnqueuePublish(draft.Id)),
            ApprovalAction.Reject => (draft.Reject(payload.Version), Notices.Rejected, null),
            _ => throw new InvalidOperationException($"Unhandled button action {payload.Action}."),
        };
        return tap.Decision.IsSuccess ? new(draft.Id, tap.Notice, tap.AfterCommit) : new(draft.Id, tap.Decision.Error.Message);
    }

    private async Task<ReplyOutcome> HandleTextAsync(ProcessApprovalReplyCommand command, CancellationToken ct)
    {
        var text = command.Text?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.StartsWith('/')) return new(null, Notices.Help); // /start and other bot commands

        var draft = command.ContextMessageId is { } replyTo ? await drafts.GetByApprovalMessageIdAsync(replyTo, ct) : null;
        if (draft is { Status: DraftStatus.PendingHadithApproval }) return new(draft.Id, Notices.HadithNeedsAButton);

        draft ??= await drafts.GetLatestPendingAsync(ct);
        if (draft is null) return new(null, Notices.NothingPending);

        var requested = draft.RequestRevision(draft.Revision, text, time.GetUtcNow());
        return requested.IsSuccess
            ? new(draft.Id, Notices.Revising, () => jobs.EnqueueRevise(draft.Id))
            : new(draft.Id, requested.Error.Message);
    }

    private sealed record ReplyOutcome(Guid? DraftId, string Notice, Action? AfterCommit = null);
}
