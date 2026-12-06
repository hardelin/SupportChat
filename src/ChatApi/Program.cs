using ChatApi.Application;
using ChatApi.Data;
using ChatApi.Presentation;
using ChatApi.Serialization;

using Microsoft.AspNetCore.HttpOverrides;

using Npgsql;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));

// Бэкенд опубликован только внутри сети compose, перед ним стоит nginx.
// Доверяем X-Forwarded-* от прокси, чтобы лимиты и логи видели адрес клиента.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

string connectionString = builder.Configuration.GetConnectionString("SupportChat")
    ?? throw new InvalidOperationException("Не задана строка подключения SupportChat.");
builder.Services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());
builder.Services.AddSingleton<Database>();

builder.Services.AddSingleton<ConversationRepository>();
builder.Services.AddSingleton<MessageRepository>();
builder.Services.AddSingleton<RatingRepository>();
builder.Services.AddSingleton<OperatorRepository>();
builder.Services.AddSingleton<ArticleRepository>();
builder.Services.AddSingleton<IdempotencyRepository>();
builder.Services.AddSingleton<AnalyticsRepository>();

builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<RateLimiter>();
builder.Services.AddSingleton<RequestAuthenticator>();
builder.Services.AddSingleton<IChatEvents, SignalRChatEvents>();
builder.Services.AddSingleton<ChatService>();
builder.Services.AddSingleton<OperatorSessionService>();
builder.Services.AddSingleton<KnowledgeBaseService>();
builder.Services.AddSingleton<IdempotencyService>();
builder.Services.AddSingleton<AnalyticsService>();
builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddHostedService<MaintenanceService>();
builder.Services.AddSignalR();

bool metricsReportRequested = MetricsReportOptions.IsRequested(args);
if (metricsReportRequested)
{
    // Отчёт печатается в файл, поэтому журнал инициализации не должен
    // смешиваться с его содержимым.
    builder.Logging.ClearProviders();
}

WebApplication app = builder.Build();

app.UseForwardedHeaders();
app.UseMiddleware<ErrorHandlingMiddleware>();
app.MapChatEndpoints();
app.MapHealthEndpoints();
app.MapHub<ChatHub>("/hubs/chat");

await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);

if (metricsReportRequested)
{
    Environment.ExitCode = await MetricsReportCommand.RunAsync(
        args,
        app.Services,
        Console.Out,
        Console.Error,
        CancellationToken.None);
    return;
}

await app.RunAsync();

/// <summary>
///  Точка входа приложения, доступная интеграционным тестам через WebApplicationFactory.
/// </summary>
public partial class Program
{
}