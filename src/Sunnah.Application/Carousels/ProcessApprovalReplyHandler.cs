using System.Text.Json;
using Microsoft.Extensions.Logging;
using Sunnah.Application.Abstractions;
using Sunnah.Domain.Common;

namespace Sunnah.Application.Carousels;

/// <summary>
/// Approve, reject or revise from a reply. The inbox row and the draft change commit together, so a redelivered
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

        if (payload.Action == ApprovalAction.Reject)
        {
            var rejected = draft.Reject(payload.Revision);
            return new(draft.Id, rejected.IsSuccess ? Notices.Rejected : rejected.Error.Message);
        }

        var approved = draft.Approve(payload.Revision);
        return approved.IsSuccess
            ? new(draft.Id, Notices.Approved, () => jobs.EnqueuePublish(draft.Id))
            : new(draft.Id, approved.Error.Message);
    }

    private async Task<ReplyOutcome> HandleTextAsync(ProcessApprovalReplyCommand command, CancellationToken ct)
    {
        var text = command.Text?.Trim() ?? string.Empty;
        if (text.Length == 0 || text.StartsWith('/')) return new(null, Notices.Help); // /start and other bot commands

        var draft = command.ContextMessageId is { } replyTo ? await drafts.GetByApprovalMessageIdAsync(replyTo, ct) : null;
        draft ??= await drafts.GetLatestPendingAsync(ct);
        if (draft is null) return new(null, Notices.NothingPending);

        var requested = draft.RequestRevision(draft.Revision, text, time.GetUtcNow());
        return requested.IsSuccess
            ? new(draft.Id, Notices.Revising, () => jobs.EnqueueRevise(draft.Id))
            : new(draft.Id, requested.Error.Message);
    }

    private sealed record ReplyOutcome(Guid? DraftId, string Notice, Action? AfterCommit = null);
}
