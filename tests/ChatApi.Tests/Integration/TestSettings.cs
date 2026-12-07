using System.Security.Cryptography;

namespace ChatApi.Tests.Integration;

internal static class TestSettings
{
    public static string ConnectionString { get; set; } = string.Empty;

    public static string JwtKeyPath { get; set; } = string.Empty;

    public static string OperatorEmail { get; } = "anna.petrova@example.com";

    public static string OperatorDisplayName { get; } = "Анна Петрова";

    // Пароль создаётся заново на каждый прогон: в репозитории нет учётных
    // данных, а база тестов пересоздаётся в PostgresFixture.
    public static string OperatorPassword { get; } =
        "test-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}