using ChatApi.Application;
using ChatApi.Data;
using ChatApi.Presentation;
using ChatApi.Serialization;

using Npgsql;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));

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
builder.Services.AddSingleton<ChatService>();
builder.Services.AddSingleton<OperatorSessionService>();
builder.Services.AddSingleton<KnowledgeBaseService>();
builder.Services.AddSingleton<IdempotencyService>();
builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddHostedService<MaintenanceService>();

WebApplication app = builder.Build();

app.UseMiddleware<ErrorHandlingMiddleware>();
app.MapChatEndpoints();

await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
await app.RunAsync();

/// <summary>
///  Точка входа приложения, доступная интеграционным тестам через WebApplicationFactory.
/// </summary>
public partial class Program
{
}