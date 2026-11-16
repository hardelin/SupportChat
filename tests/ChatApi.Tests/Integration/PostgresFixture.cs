using System.Security.Cryptography;

using Npgsql;

using Testcontainers.PostgreSql;

using Xunit;

namespace ChatApi.Tests.Integration;

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string ConnectionStringVariable = "ConnectionStrings__SupportChat";
    private const string JwtKeyPathVariable = "Jwt__KeyPath";
    private const string StartupAttemptsVariable = "Database__StartupAttempts";
    private const string EnvironmentVariable = "ASPNETCORE_ENVIRONMENT";

    private PostgreSqlContainer? _container;
    private string? _keyDirectory;
    private string? _previousConnectionString;
    private string? _previousJwtKeyPath;
    private string? _previousStartupAttempts;
    private string? _previousEnvironment;

    public async Task InitializeAsync()
    {
        string? externalConnectionString = Environment.GetEnvironmentVariable("TEST_POSTGRES_CONNECTION");
        if (string.IsNullOrWhiteSpace(externalConnectionString))
        {
            _container = new PostgreSqlBuilder("postgres:18-alpine")
                .WithDatabase("support_chat_tests")
                .WithUsername("support_chat")
                .WithPassword("support_chat")
                .Build();
            await _container.StartAsync();
            TestSettings.ConnectionString = _container.GetConnectionString();
        }
        else
        {
            TestSettings.ConnectionString = externalConnectionString;
        }

        _keyDirectory = Path.Combine(Path.GetTempPath(), "chatapi-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_keyDirectory);
        TestSettings.JwtKeyPath = Path.Combine(_keyDirectory, "jwt-signing-key.pem");
        using (RSA rsa = RSA.Create(2048))
        {
            File.WriteAllText(TestSettings.JwtKeyPath, rsa.ExportRSAPrivateKeyPem());
        }

        _previousConnectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        _previousJwtKeyPath = Environment.GetEnvironmentVariable(JwtKeyPathVariable);
        _previousStartupAttempts = Environment.GetEnvironmentVariable(StartupAttemptsVariable);
        _previousEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        Environment.SetEnvironmentVariable(ConnectionStringVariable, TestSettings.ConnectionString);
        Environment.SetEnvironmentVariable(JwtKeyPathVariable, TestSettings.JwtKeyPath);
        Environment.SetEnvironmentVariable(StartupAttemptsVariable, "1");
        Environment.SetEnvironmentVariable(EnvironmentVariable, "Testing");

        await ResetSchemaAsync();
    }

    public async Task DisposeAsync()
    {
        Environment.SetEnvironmentVariable(ConnectionStringVariable, _previousConnectionString);
        Environment.SetEnvironmentVariable(JwtKeyPathVariable, _previousJwtKeyPath);
        Environment.SetEnvironmentVariable(StartupAttemptsVariable, _previousStartupAttempts);
        Environment.SetEnvironmentVariable(EnvironmentVariable, _previousEnvironment);

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        if (_keyDirectory is not null && Directory.Exists(_keyDirectory))
        {
            Directory.Delete(_keyDirectory, recursive: true);
        }
    }

    private async Task ResetSchemaAsync()
    {
        const string sql = "DROP SCHEMA IF EXISTS support_chat CASCADE;";
        await using NpgsqlConnection connection = new(TestSettings.ConnectionString);
        await connection.OpenAsync();
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}