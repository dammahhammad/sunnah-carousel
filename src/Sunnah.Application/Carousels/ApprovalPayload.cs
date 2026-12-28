using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Sunnah.Application.Carousels;

public enum ApprovalAction { Approve, Reject }

/// <summary>
/// What an Approve/Reject button carries: <c>A:{draftId}:{revision}</c>. At most 47 bytes, inside Telegram's
/// 64-byte callback limit. The revision makes taps on an older preview detectable.
/// </summary>
public sealed record ApprovalPayload(ApprovalAction Action, Guid DraftId, int Revision)
{
    public const int MaxBytes = 64;

    public string Format() => $"{(Action == ApprovalAction.Approve ? 'A' : 'R')}:{DraftId:N}:{Revision.ToString(CultureInfo.InvariantCulture)}";

    public static bool TryParse(string? value, [NotNullWhen(true)] out ApprovalPayload? payload)
    {
        payload = null;
        var parts = value?.Split(':');
        if (parts is not { Length: 3 }) return false;

        ApprovalAction? action = parts[0] switch
        {
            "A" => ApprovalAction.Approve,
            "R" => ApprovalAction.Reject,
            _ => null,
        };
        if (action is null
            || !Guid.TryParseExact(parts[1], "N", out var draftId)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var revision))
            return false;

        payload = new ApprovalPayload(action.Value, draftId, revision);
        return true;
    }
}

public enum ReplyKind { Button, Text }

/// <summary>A reply from the approval channel, already authenticated and mapped by its adapter.</summary>
public sealed record ProcessApprovalReplyCommand(
    string Provider,
    string ProviderMessageId,
    string From,
    ReplyKind Kind,
    string? ButtonPayload,
    string? Text,
    string? ContextMessageId,
    DateTimeOffset ReceivedAt);
