using System.Security.Cryptography;

using ChatApi.Application;
using ChatApi.Data;
using ChatApi.Presentation;
using ChatApi.Serialization;

using Microsoft.AspNetCore.HttpOverrides;

using Npgsql;

using Prometheus;

// Генерация ключа подписи JWT для Docker secret. Выполняется до создания
// приложения, поэтому не требует базы данных и остальных настроек.
if (args.Length == 2
    && string.Equals(args[0], "--generate-jwt-key", StringComparison.Ordinal)
    && !string.IsNullOrWhiteSpace(args[1]))
{
    string keyPath = Path.GetFullPath(args[1]);
    string? keyDirectory = Path.GetDirectoryName(keyPath);
    if (!string.IsNullOrEmpty(keyDirectory))
    {
        Directory.CreateDirectory(keyDirectory);
    }

    using RSA rsa = RSA.Create(2048);
    await File.WriteAllTextAsync(keyPath, rsa.ExportRSAPrivateKeyPem());
    Console.WriteLine($"Ключ подписи JWT создан: {keyPath}");
    return;
}

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));

// Сервер не должен раскрывать свою версию и уметь принимать бесконечно большие
// тела запросов: все сценарии API укладываются в 64 КБ.
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 64 * 1024;
});

// Бэкенд опубликован только внутри сети compose, перед ним стоит nginx.
// Доверяем X-Forwarded-* от прокси, чтобы лимиты и логи видели адрес клиента.
// В тестах и при прямом запуске заголовки не используются: клиент может
// подставить любой адрес, а это обошло бы ограничения по IP.
bool reverseProxyEnabled = builder.Configuration.GetValue("ReverseProxy:Enabled", false);
if (reverseProxyEnabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

string connectionString = builder.Configuration.GetConnectionString("SupportChat")
    ?? throw new InvalidOperationException(
        "Не задана строка подключения SupportChat. Задайте переменную окружения " +
        "ConnectionStrings__SupportChat или user secrets (см. .env.example).");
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
builder.Services.AddSingleton<OperatorRegistrationService>();
builder.Services.AddSingleton<KnowledgeBaseService>();
builder.Services.AddSingleton<IdempotencyService>();
builder.Services.AddSingleton<ChatMetrics>();
builder.Services.AddSingleton<AnalyticsService>();
builder.Services.AddSingleton<BusinessMetricsService>();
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

if (reverseProxyEnabled)
{
    app.UseForwardedHeaders();
}

// Заголовки добавляются через OnStarting, поэтому попадают и в ответы об ошибках.
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseRouting();
app.UseMiddleware<HttpMetricsMiddleware>();
app.UseMiddleware<ErrorHandlingMiddleware>();
ChatMetrics chatMetrics = app.Services.GetRequiredService<ChatMetrics>();
app.MapChatEndpoints();
app.MapHealthEndpoints();
app.MapMetrics(settings => settings.Registry = chatMetrics.Registry);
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

// Начальные значения бизнес-метрик нужны до приёма первых запросов; дальше
// они меняются в точках изменения состояния диалогов и подключений.
await app.Services.GetRequiredService<BusinessMetricsService>().RefreshAllSafelyAsync(CancellationToken.None);

await app.RunAsync();

/// <summary>
///  Точка входа приложения, доступная интеграционным тестам через WebApplicationFactory.
/// </summary>
public partial class Program
{
}