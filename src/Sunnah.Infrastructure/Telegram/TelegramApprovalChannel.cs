using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Telegram;

/// <summary>
/// Sends the hadith as text with Accept/Reject buttons and, later, the preview: the slides as an album, then a message
/// with the caption and Approve/Reject buttons.
/// </summary>
public sealed class TelegramApprovalChannel(
    TelegramApi api, IOptions<AppSettings> options, ILogger<TelegramApprovalChannel> logger) : IApprovalChannel
{
    private const int MaxMessageChars = 4096;

    public Task<Result<string>> SendHadithForApprovalAsync(HadithApprovalRequest request, CancellationToken ct)
    {
        var hadith = request.Hadith;
        var narrator = hadith.Narrator.Length > 0 ? hadith.Narrator + "\n" : string.Empty;
        var text = $"{hadith.Citation.Display} · {hadith.Citation.Grade ?? "no grade"} · {hadith.Text.Length} characters · {request.SlideCount} slides\n\n"
            + $"{narrator}{hadith.Text}\n\n{hadith.Citation.SourceUrl}";

        return SendWithButtonsAsync(
            text,
            ("✅ Use this hadith", new ApprovalPayload(ApprovalAction.AcceptHadith, request.DraftId, request.Attempt)),
            ("❌ Reject", new ApprovalPayload(ApprovalAction.RejectHadith, request.DraftId, request.Attempt)),
            ct);
    }

    public async Task<Result<string>> SendForApprovalAsync(ApprovalRequest request, CancellationToken ct)
    {
        var album = await api.SendMediaGroupAsync(options.Value.Telegram.ApproverUserId, request.SlideUrls, ct);
        if (album.IsFailure) return album.Error;

        var text = $"{request.CitationDisplay} · revision {request.Revision}\n\n{request.Caption}\n\n"
            + "Tap a button, or reply to this message with the changes you want.";
        if (text.Length > MaxMessageChars) text = text[..(MaxMessageChars - 1)] + "…";

        return await SendWithButtonsAsync(
            text,
            ("✅ Approve", new ApprovalPayload(ApprovalAction.Approve, request.DraftId, request.Revision)),
            ("❌ Reject", new ApprovalPayload(ApprovalAction.Reject, request.DraftId, request.Revision)),
            ct);
    }

    public async Task<Result> SendNoticeAsync(string text, CancellationToken ct)
    {
        var sent = await api.SendMessageAsync(options.Value.Telegram.ApproverUserId, text, null, ct);
        // Callers carry on without the notice, so this log line is the only trace of it.
        if (sent.IsFailure) logger.LogWarning("Couldn't send a notice to the approver: {Error}", sent.Error.Message);
        return sent;
    }

    private async Task<Result<string>> SendWithButtonsAsync(
        string text, (string Label, ApprovalPayload Payload) yes, (string Label, ApprovalPayload Payload) no, CancellationToken ct)
    {
        var markup = new
        {
            inlineKeyboard = new[]
            {
                new[]
                {
                    new { text = yes.Label, callbackData = yes.Payload.Format() },
                    new { text = no.Label, callbackData = no.Payload.Format() },
                },
            },
        };

        var sent = await api.SendMessageAsync(options.Value.Telegram.ApproverUserId, text, markup, ct);
        if (sent.IsFailure) return sent.Error;
        return sent.Value.MessageId.ToString(CultureInfo.InvariantCulture);
    }
}
