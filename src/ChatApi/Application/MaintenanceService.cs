using ChatApi.Data;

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
    ILogger<MaintenanceService> logger) : BackgroundService
{
    private static readonly TimeSpan ConversationRetention = TimeSpan.FromDays(90);
    private static readonly TimeSpan SessionRetention = TimeSpan.FromHours(24);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
        catch (OperationCanceledException)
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

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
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