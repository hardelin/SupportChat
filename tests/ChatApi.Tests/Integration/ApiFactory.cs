using ChatApi.Application;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChatApi.Tests.Integration;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public T Resolve<T>()
        where T : notnull =>
        Services.GetRequiredService<T>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(
            (_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:SupportChat"] = TestSettings.ConnectionString,
                ["Jwt:KeyPath"] = TestSettings.JwtKeyPath,
                ["Database:StartupAttempts"] = "1",
                ["Logging:LogLevel:Default"] = "Warning",
            }));
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            ServiceDescriptor? maintenance = services.SingleOrDefault(
                descriptor => descriptor.ServiceType == typeof(IHostedService)
                    && descriptor.ImplementationType == typeof(MaintenanceService));
            if (maintenance is not null)
            {
                _ = services.Remove(maintenance);
            }
        });
    }
}