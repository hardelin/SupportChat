using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

using ChatApi.Application;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class TokenServiceTests
{
    private const string Issuer = "support-chat-tests";
    private const string Audience = "support-chat-tests-console";

    [Fact]
    public void CreateToken_CanBeValidatedAndContainsClaims()
    {
        using TempDirectory directory = new();
        string keyPath = Path.Combine(directory.Path, "keys", "jwt-signing-key.pem");
        using TokenService service = CreateService(keyPath);
        Guid operatorId = Guid.NewGuid();
        Guid sessionId = Guid.NewGuid();

        string token = service.CreateToken(
            operatorId,
            sessionId,
            "Анна Петрова",
            DateTimeOffset.UtcNow.AddHours(1));

        ClaimsPrincipal? principal = service.ValidateToken(token);

        Assert.NotNull(principal);
        Assert.Equal(operatorId.ToString(), principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
        Assert.Equal(sessionId.ToString(), principal.FindFirst("sid")?.Value);
        Assert.Equal("Анна Петрова", principal.FindFirst(JwtRegisteredClaimNames.Name)?.Value);
        Assert.True(File.Exists(keyPath));
    }

    [Fact]
    public void CreateToken_ReusesExistingKeyFile()
    {
        using TempDirectory directory = new();
        string keyPath = Path.Combine(directory.Path, "jwt-signing-key.pem");
        string token;
        using (TokenService first = CreateService(keyPath))
        {
            token = first.CreateToken(Guid.NewGuid(), Guid.NewGuid(), "Оператор", DateTimeOffset.UtcNow.AddHours(1));
        }

        using TokenService second = CreateService(keyPath);

        Assert.NotNull(second.ValidateToken(token));
    }

    [Fact]
    public void ValidateToken_RejectsExpiredToken()
    {
        using TempDirectory directory = new();
        FakeTimeProvider timeProvider = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        using TokenService service = CreateService(Path.Combine(directory.Path, "key.pem"), timeProvider);
        string token = service.CreateToken(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Оператор",
            timeProvider.GetUtcNow().AddMinutes(5));

        timeProvider.Advance(TimeSpan.FromMinutes(10));

        Assert.Null(service.ValidateToken(token));
    }

    [Fact]
    public void ValidateToken_RejectsTamperedToken()
    {
        using TempDirectory directory = new();
        using TokenService service = CreateService(Path.Combine(directory.Path, "key.pem"));
        string token = service.CreateToken(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Оператор",
            DateTimeOffset.UtcNow.AddHours(1));
        char replacement = token[^1] == 'a' ? 'b' : 'a';
        string tampered = token[..^1] + replacement;

        Assert.Null(service.ValidateToken(tampered));
    }

    [Fact]
    public void ValidateToken_RejectsTokenSignedByAnotherKey()
    {
        using TempDirectory directory = new();
        using TokenService issuer = CreateService(Path.Combine(directory.Path, "first.pem"));
        using TokenService validator = CreateService(Path.Combine(directory.Path, "second.pem"));
        string token = issuer.CreateToken(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Оператор",
            DateTimeOffset.UtcNow.AddHours(1));

        Assert.Null(validator.ValidateToken(token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    public void ValidateToken_RejectsMalformedToken(string token)
    {
        using TempDirectory directory = new();
        using TokenService service = CreateService(Path.Combine(directory.Path, "key.pem"));

        Assert.Null(service.ValidateToken(token));
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        using TempDirectory directory = new();
        TokenService service = CreateService(Path.Combine(directory.Path, "key.pem"));

        service.Dispose();
        service.Dispose();
    }

    private static TokenService CreateService(string keyPath, TimeProvider? timeProvider = null)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = Issuer,
                ["Jwt:Audience"] = Audience,
                ["Jwt:KeyPath"] = keyPath,
            })
            .Build();
        return new TokenService(
            configuration,
            new FakeWebHostEnvironment(),
            NullLogger<TokenService>.Instance,
            timeProvider ?? TimeProvider.System);
    }

    private sealed class FakeTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan delta) => _utcNow += delta;
    }
}