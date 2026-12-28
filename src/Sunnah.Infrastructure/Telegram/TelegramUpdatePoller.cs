using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sunnah.Application.Abstractions;
using Sunnah.Application.Carousels;
using Sunnah.Domain.Common;

namespace Sunnah.Infrastructure.Telegram;

/// <summary>
/// Long-polls getUpdates and handles one update at a time. The offset only moves past an update after it was
/// handled, which confirms it to Telegram; a crash before that means redelivery, and the inbox skips the duplicate.
/// Telegram allows a single getUpdates consumer per bot, so run one instance (or switch to a webhook).
/// </summary>
public sealed class TelegramUpdatePoller(
    TelegramApi api,
    IServiceScopeFactory scopes,
    IOptions<AppSettings> options,
    TimeProvider time,
    ILogger<TelegramUpdatePoller> logger) : BackgroundService
{
    private const int MaxAttempts = 3;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        long offset = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var batch = await api.GetUpdatesAsync(offset, options.Value.Telegram.PollTimeoutSeconds, stoppingToken);
                if (batch.IsFailure)
                {
                    logger.LogWarning("Polling Telegram failed: {Error}", batch.Error.Message);
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                foreach (var update in batch.Value)
                {
                    await HandleAsync(update, stoppingToken);
                    offset = update.UpdateId + 1;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogError(e, "Telegram poll loop error");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task HandleAsync(TgUpdate update, CancellationToken ct)
    {
        var command = TelegramUpdateMapper.Map(update, options.Value.Telegram.ApproverUserId, time.GetUtcNow());
        if (command is null)
        {
            logger.LogInformation("Ignored Telegram update {UpdateId}: not from the approver, or not text or a button", update.UpdateId);
            return;
        }

        // Stops the button's loading spinner; best effort.
        if (update.CallbackQuery is { } callback) await api.AnswerCallbackQueryAsync(callback.Id, ct);

        for (var attempt = 1; ; attempt++)
        {
            Result result;
            try
            {
                using var scope = scopes.CreateScope();
                result = await scope.ServiceProvider.GetRequiredService<ProcessApprovalReplyHandler>().HandleAsync(command, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "Handling Telegram update {UpdateId} threw", update.UpdateId);
                result = Error.Failure("Telegram.Update", e.Message);
            }

            if (result.IsSuccess) return;

            if (attempt == MaxAttempts)
            {
                logger.LogError("Skipping Telegram update {UpdateId} after {Attempts} attempts: {Error}", update.UpdateId, attempt, result.Error.Message);
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IApprovalChannel>()
                    .SendNoticeAsync("⚠️ I couldn't process your last message. Please try again.", ct);
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
        }
    }
}
