using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Регистрация оператора. Ответ не зависит от того, занят ли адрес:
///  это не даёт злоумышленнику перечислять зарегистрированных пользователей.
/// </summary>
public sealed class OperatorRegistrationService(
    Database database,
    OperatorRepository operators,
    PasswordHasher passwordHasher,
    ILogger<OperatorRegistrationService> logger)
{
    public async Task RegisterAsync(
        string? emailValue,
        string? passwordValue,
        string? displayNameValue,
        string clientIp,
        CancellationToken cancellationToken)
    {
        string email = Validation.Email(emailValue);
        string password = Validation.Password(passwordValue);
        string displayName = Validation.DisplayName(displayNameValue);

        // Хеш считается всегда, в том числе для занятого адреса: иначе по времени
        // ответа можно было бы отличить новую регистрацию от существующей учётной записи.
        string passwordHash = passwordHasher.Hash(password);

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        bool created = await operators.CreateAsync(connection, email, passwordHash, displayName, cancellationToken);

        if (created)
        {
            logger.LogInformation(
                "Security event: operator registered. Email {Email}, IP {ClientIp}.",
                email,
                clientIp);
        }
        else
        {
            logger.LogWarning(
                "Security event: registration for an existing email was ignored. IP {ClientIp}.",
                clientIp);
        }
    }
}