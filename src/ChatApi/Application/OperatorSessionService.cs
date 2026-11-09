using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Вход и выход оператора, отзыв сессий.
/// </summary>
public sealed class OperatorSessionService(
    Database database,
    OperatorRepository operators,
    PasswordHasher passwordHasher,
    TokenService tokenService)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

    public async Task<OperatorSessionResult> LoginAsync(
        string? emailValue,
        string? passwordValue,
        CancellationToken cancellationToken)
    {
        string email = Validation.Email(emailValue);
        string password = Validation.Password(passwordValue);

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Operator? supportOperator = await operators.FindByEmailAsync(connection, email, cancellationToken);
        if (supportOperator is null
            || !supportOperator.IsActive
            || !passwordHasher.Verify(password, supportOperator.PasswordHash))
        {
            throw ApiException.Unauthorized("Неверный email или пароль.");
        }

        Guid sessionId = Guid.NewGuid();
        DateTimeOffset issuedAt = DateTimeOffset.UtcNow;
        DateTimeOffset expiresAt = issuedAt.Add(SessionLifetime);
        await operators.CreateSessionAsync(
            connection,
            new OperatorSession(sessionId, supportOperator.Id, issuedAt, expiresAt, null),
            cancellationToken);
        string token = tokenService.CreateToken(
            supportOperator.Id,
            sessionId,
            supportOperator.DisplayName,
            expiresAt);
        return new OperatorSessionResult(
            sessionId,
            token,
            expiresAt,
            supportOperator.Id,
            supportOperator.DisplayName);
    }

    public async Task LogoutAsync(Actor actor, Guid sessionId, CancellationToken cancellationToken)
    {
        if (actor.Type != ActorType.Operator || actor.OperatorId is null)
        {
            throw ApiException.Forbidden();
        }

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        OperatorSession? session = await operators.FindSessionAsync(connection, sessionId, cancellationToken)
            ?? throw ApiException.NotFound("Сессия не найдена.");
        if (session.OperatorId != actor.OperatorId)
        {
            throw ApiException.Forbidden("Нельзя завершить чужую сессию.");
        }

        if (session.RevokedAt is null)
        {
            await operators.RevokeSessionAsync(connection, sessionId, actor.OperatorId.Value, cancellationToken);
        }
    }
}