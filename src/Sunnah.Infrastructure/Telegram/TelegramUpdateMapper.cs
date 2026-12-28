using System.Globalization;
using Sunnah.Application.Carousels;

namespace Sunnah.Infrastructure.Telegram;

/// <summary>Turns a Telegram update into an approval command, or null if it's not from the approver or not a reply we handle.</summary>
public static class TelegramUpdateMapper
{
    public const string Provider = "telegram";

    public static ProcessApprovalReplyCommand? Map(TgUpdate update, long approverUserId, DateTimeOffset now)
    {
        var updateId = update.UpdateId.ToString(CultureInfo.InvariantCulture);

        if (update.CallbackQuery is { } callback)
        {
            if (callback.From.Id != approverUserId) return null;
            return new ProcessApprovalReplyCommand(
                Provider, updateId, Id(callback.From.Id), ReplyKind.Button, callback.Data, null,
                callback.Message is null ? null : Id(callback.Message.MessageId), now);
        }

        if (update.Message is { Text: not null, From: not null } message)
        {
            if (message.From.Id != approverUserId) return null;
            return new ProcessApprovalReplyCommand(
                Provider, updateId, Id(message.From.Id), ReplyKind.Text, null, message.Text,
                message.ReplyToMessage is null ? null : Id(message.ReplyToMessage.MessageId),
                DateTimeOffset.FromUnixTimeSeconds(message.Date));
        }

        return null;
    }

    private static string Id(long value) => value.ToString(CultureInfo.InvariantCulture);
}
