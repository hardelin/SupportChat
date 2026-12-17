using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ChatApi.Tests.Integration;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    private readonly IReadOnlyDictionary<string, string?> _settings;

    public ApiFactory(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        Dictionary<string, string?> settings = new()
        {
            ["ConnectionStrings:SupportChat"] = TestSettings.ConnectionString,
            ["Jwt:KeyPath"] = TestSettings.JwtKeyPath,
            ["Seed:OperatorEmail"] = TestSettings.OperatorEmail,
            ["Seed:OperatorPassword"] = TestSettings.OperatorPassword,
            ["Seed:OperatorDisplayName"] = TestSettings.OperatorDisplayName,
            ["Database:StartupAttempts"] = "1",
            ["Logging:LogLevel:Default"] = "Warning",

            // Фоновая регламентная задача по умолчанию не должна вмешиваться в тесты.
            ["Maintenance:InitialDelaySeconds"] = "3600",
            ["Maintenance:IntervalSeconds"] = "3600",
            ["Monitoring:InitialDelaySeconds"] = "3600",
            ["Monitoring:IntervalSeconds"] = "3600",
        };

        if (overrides is not null)
        {
            foreach (KeyValuePair<string, string?> item in overrides)
            {
                settings[item.Key] = item.Value;
            }
        }

        _settings = settings;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(_settings));
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }
}