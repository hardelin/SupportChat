using ChatApi.Data;

using Microsoft.Extensions.Configuration;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Ежедневные регламентные задачи: автозакрытие, очистка, сессии.
/// </summary>
public sealed class MaintenanceService(
    ChatService chatService,
    Database database,
    ConversationRepository conversations,
    OperatorRepository operators,
    IdempotencyRepository idempotency,
    RateLimiter rateLimiter,
    IConfiguration configuration,
    ILogger<MaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan ConversationRetention = TimeSpan.FromDays(90);
    private static readonly TimeSpan SessionRetention = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan initialDelay = TimeSpan.FromSeconds(
            Math.Max(0, configuration.GetValue("Maintenance:InitialDelaySeconds", 30)));
        TimeSpan interval = TimeSpan.FromSeconds(
            Math.Max(1, configuration.GetValue("Maintenance:IntervalSeconds", 3600)));

        if (!await DelayAsync(initialDelay, stoppingToken))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Ошибка регламентной задачи.");
            }

            if (!await DelayAsync(interval, stoppingToken))
            {
                return;
            }
        }
    }

    private static async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(delay, cancellationToken);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        int closed = await chatService.CloseInactiveAsync(cancellationToken);

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        int deletedConversations = await conversations.DeleteClosedBeforeAsync(
            connection,
            ConversationRetention,
            cancellationToken);
        int deletedSessions = await operators.DeleteExpiredSessionsAsync(connection, SessionRetention, cancellationToken);
        int deletedIdempotency = await idempotency.DeleteExpiredAsync(connection, cancellationToken);
        rateLimiter.Cleanup();

        if (deletedConversations + deletedSessions + deletedIdempotency > 0)
        {
            logger.LogInformation(
                "Очистка: диалогов {Conversations}, сессий {Sessions}, ключей идемпотентности {Idempotency}; автозакрыто {Closed}.",
                deletedConversations,
                deletedSessions,
                deletedIdempotency,
                closed);
        }
    }
}