using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Sunnah.Application.Carousels;

/// <summary>The values are the letters sent to Telegram, so changing one breaks buttons already in the chat.</summary>
public enum ApprovalAction { Approve = 'A', Reject = 'R', AcceptHadith = 'H', RejectHadith = 'N' }

/// <summary>
/// What a button carries: <c>A:{draftId}:{version}</c>. At most 47 bytes, inside Telegram's 64-byte callback limit.
/// The version is the preview's revision, or the hadith's attempt, and makes taps on an older message detectable.
/// </summary>
public sealed record ApprovalPayload(ApprovalAction Action, Guid DraftId, int Version)
{
    public const int MaxBytes = 64;

    public string Format() => $"{(char)Action}:{DraftId:N}:{Version.ToString(CultureInfo.InvariantCulture)}";

    public static bool TryParse(string? value, [NotNullWhen(true)] out ApprovalPayload? payload)
    {
        payload = null;
        if (value?.Split(':') is not [[var code], var id, var number]
            || !Enum.IsDefined((ApprovalAction)code)
            || !Guid.TryParseExact(id, "N", out var draftId)
            || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            return false;

        payload = new ApprovalPayload((ApprovalAction)code, draftId, version);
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
