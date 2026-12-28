using Microsoft.Extensions.Options;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Telegram;

/// <summary>The handful of Bot API methods we use, over plain HttpClient.</summary>
public sealed class TelegramApi(IHttpClientFactory httpClients, IOptions<AppSettings> options)
{
    public const string SendClient = "telegram";
    public const string PollClient = "telegram-poll";

    public Task<Result<TgMessage>> SendMessageAsync(long chatId, string text, object? replyMarkup, CancellationToken ct) =>
        CallAsync<TgMessage>(SendClient, "sendMessage", new { chatId, text, replyMarkup }, ct);

    public Task<Result<TgMessage[]>> SendMediaGroupAsync(long chatId, IEnumerable<Uri> photos, CancellationToken ct) =>
        CallAsync<TgMessage[]>(SendClient, "sendMediaGroup", new { chatId, media = photos.Select(p => new { type = "photo", media = p.ToString() }) }, ct);

    public Task<Result<bool>> AnswerCallbackQueryAsync(string callbackQueryId, CancellationToken ct) =>
        CallAsync<bool>(SendClient, "answerCallbackQuery", new { callbackQueryId }, ct);

    public Task<Result<TgUpdate[]>> GetUpdatesAsync(long offset, int timeoutSeconds, CancellationToken ct) =>
        CallAsync<TgUpdate[]>(PollClient, "getUpdates", new { offset, timeout = timeoutSeconds, allowedUpdates = new[] { "message", "callback_query" } }, ct);

    private async Task<Result<T>> CallAsync<T>(string client, string method, object payload, CancellationToken ct)
    {
        // Absolute on purpose: tokens contain a colon, so a relative "bot123:abc/…" would be read as the scheme "bot123".
        var url = $"{options.Value.Telegram.BaseUrl.TrimEnd('/')}/bot{options.Value.Telegram.BotToken}/{method}";
        var reply = await httpClients.CreateClient(client).PostAsync<TgResponse<T>>($"Telegram {method}", url, payload, HttpHelper.SnakeCase, ct);
        if (reply.IsFailure) return reply.Error;

        return reply.Value is { Ok: true, Result: not null }
            ? reply.Value.Result!
            : Error.Failure($"Telegram.{method}", $"Telegram {method} failed: {reply.Value.Description}");
    }
}

public sealed record TgResponse<T>(bool Ok, T? Result, string? Description);

public sealed record TgUpdate(long UpdateId, TgMessage? Message, TgCallbackQuery? CallbackQuery);

public sealed record TgMessage(long MessageId, TgUser? From, long Date, string? Text, TgMessage? ReplyToMessage);

public sealed record TgCallbackQuery(string Id, TgUser From, TgMessage? Message, string? Data);

public sealed record TgUser(long Id);
