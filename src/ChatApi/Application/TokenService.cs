using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

namespace ChatApi.Application;

/// <summary>
///  Выпуск и проверка JWT оператора (RS256).
/// </summary>
public sealed class TokenService : IDisposable
{
    private const string DefaultIssuer = "support-chat";
    private const string DefaultAudience = "support-chat-console";
    private readonly RSA _rsa;
    private readonly RsaSecurityKey _securityKey;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly JwtSecurityTokenHandler _handler;
    private readonly ILogger<TokenService> _logger;
    private readonly TimeProvider _timeProvider;
    private bool _disposed;

    public TokenService(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<TokenService> logger,
        TimeProvider timeProvider)
    {
        _logger = logger;
        _timeProvider = timeProvider;
        _issuer = configuration["Jwt:Issuer"] ?? DefaultIssuer;
        _audience = configuration["Jwt:Audience"] ?? DefaultAudience;
        string keyPath = configuration["Jwt:KeyPath"] ?? "keys/jwt-signing-key.pem";
        string fullPath = Path.IsPathRooted(keyPath)
            ? keyPath
            : Path.Combine(environment.ContentRootPath, keyPath);

        _rsa = RSA.Create();
        if (File.Exists(fullPath))
        {
            _rsa.ImportFromPem(File.ReadAllText(fullPath));
        }
        else
        {
            _rsa.KeySize = 2048;
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(fullPath, _rsa.ExportRSAPrivateKeyPem());
            _logger.LogInformation("Создан новый ключ подписи JWT: {Path}", fullPath);
        }

        _securityKey = new RsaSecurityKey(_rsa)
        {
            KeyId = "support-chat",

            // Не кешируем провайдер подписи в статическом кеше: иначе после
            // освобождения ключа старый провайдер переиспользуется новым
            // экземпляром приложения (важно для интеграционных тестов).
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
        };
        _handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
    }

    public string CreateToken(Guid operatorId, Guid sessionId, string displayName, DateTimeOffset expiresAt)
    {
        Claim[] claims =
        [
            new(JwtRegisteredClaimNames.Sub, operatorId.ToString()),
            new("sid", sessionId.ToString()),
            new(JwtRegisteredClaimNames.Name, displayName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        ];
        SigningCredentials credentials = new(_securityKey, SecurityAlgorithms.RsaSha256);
        DateTimeOffset issuedAt = _timeProvider.GetUtcNow();
        JwtSecurityToken token = new(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: issuedAt.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: credentials);
        return _handler.WriteToken(token);
    }

    public ClaimsPrincipal? ValidateToken(string token)
    {
        TimeSpan clockSkew = TimeSpan.FromSeconds(30);
        TokenValidationParameters parameters = new()
        {
            ValidateIssuer = true,
            ValidIssuer = _issuer,
            ValidateAudience = true,
            ValidAudience = _audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = _securityKey,
            ValidateLifetime = true,
            ClockSkew = clockSkew,
            LifetimeValidator = (notBefore, expires, _, _) => IsLifetimeValid(notBefore, expires, clockSkew),
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
        };

        try
        {
            return _handler.ValidateToken(token, parameters, out _);
        }
        catch (Exception exception) when (exception is SecurityTokenException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _rsa.Dispose();
    }

    private bool IsLifetimeValid(DateTime? notBefore, DateTime? expires, TimeSpan clockSkew)
    {
        DateTime utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        return (notBefore is null || utcNow + clockSkew >= notBefore.Value)
            && (expires is null || utcNow - clockSkew < expires.Value);
    }
}