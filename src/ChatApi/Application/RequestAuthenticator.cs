using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

using ChatApi.Data;
using ChatApi.Domain;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Определяет роль запроса по заголовку Authorization.
/// </summary>
public sealed class RequestAuthenticator(
    Database database,
    TokenService tokenService,
    OperatorRepository operatorRepository)
{
    public async Task<Actor?> AuthenticateAsync(HttpContext context, CancellationToken cancellationToken)
    {
        string? header = context.Request.Headers.Authorization;
        if (string.IsNullOrWhiteSpace(header))
        {
            return null;
        }

        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            throw ApiException.Unauthorized();
        }

        string token = header[prefix.Length..].Trim();
        if (token.Length == 0)
        {
            throw ApiException.Unauthorized();
        }

        return await AuthenticateTokenAsync(token, cancellationToken) ?? throw ApiException.Unauthorized();
    }

    public Task<Actor?> AuthenticateTokenAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult<Actor?>(null);
        }

        return token.Count(character => character == '.') == 2
            ? AuthenticateOperatorActorAsync(token, cancellationToken)
            : AuthenticateVisitorActorAsync(token, cancellationToken);
    }

    public async Task<Actor> RequireActorAsync(HttpContext context, CancellationToken cancellationToken) =>
        await AuthenticateAsync(context, cancellationToken) ?? throw ApiException.Unauthorized();

    public async Task<Actor> RequireOperatorAsync(HttpContext context, CancellationToken cancellationToken)
    {
        Actor actor = await RequireActorAsync(context, cancellationToken);
        if (actor.Type != ActorType.Operator)
        {
            throw ApiException.Forbidden();
        }

        return actor;
    }

    public async Task<Actor> RequireVisitorAsync(HttpContext context, CancellationToken cancellationToken)
    {
        Actor actor = await RequireActorAsync(context, cancellationToken);
        if (actor.Type != ActorType.Visitor)
        {
            throw ApiException.Forbidden();
        }

        return actor;
    }

    private async Task<Actor?> AuthenticateOperatorActorAsync(string token, CancellationToken cancellationToken)
    {
        ClaimsPrincipal? principal = tokenService.ValidateToken(token);
        if (principal is null)
        {
            throw ApiException.Unauthorized();
        }

        string? subject = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        string? sessionIdText = principal.FindFirst("sid")?.Value;
        if (!Guid.TryParse(subject, out Guid operatorId) || !Guid.TryParse(sessionIdText, out Guid sessionId))
        {
            throw ApiException.Unauthorized();
        }

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        ActiveOperatorSession? session = await operatorRepository.FindActiveSessionAsync(
            connection,
            sessionId,
            cancellationToken);
        if (session is null || session.OperatorId != operatorId)
        {
            throw ApiException.Unauthorized();
        }

        return Actor.ForOperator(operatorId, session.DisplayName, sessionId);
    }

    private async Task<Actor?> AuthenticateVisitorActorAsync(string token, CancellationToken cancellationToken)
    {
        byte[] tokenHash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        Guid? conversationId = await operatorRepository.FindVisitorConversationAsync(
            connection,
            tokenHash,
            cancellationToken);
        return conversationId is null
            ? throw ApiException.Unauthorized()
            : Actor.ForVisitor(conversationId.Value);
    }
}