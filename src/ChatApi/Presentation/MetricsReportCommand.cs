using System.Text.Json;

using ChatApi.Application;
using ChatApi.Domain;
using ChatApi.Serialization;

using Microsoft.Extensions.DependencyInjection;

namespace ChatApi.Presentation;

/// <summary>
///  Внутренний отчёт по метрикам: считается сервером и сохраняется в JSON.
///  Публичного HTTP-метода для метрик нет.
/// </summary>
public static class MetricsReportCommand
{
    private static readonly JsonSerializerOptions ReportJsonOptions = CreateReportJsonOptions();

    public static async Task<int> RunAsync(
        IReadOnlyList<string> args,
        IServiceProvider services,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (!MetricsReportOptions.TryParse(args, out MetricsReportOptions? options, out string? parseError)
            || options is null)
        {
            await error.WriteLineAsync(parseError ?? "Не удалось разобрать параметры отчёта.");
            return 2;
        }

        try
        {
            AnalyticsService analytics = services.GetRequiredService<AnalyticsService>();
            ProductMetrics metrics = await analytics.GetMetricsAsync(
                options.From,
                options.To,
                cancellationToken);
            string json = JsonSerializer.Serialize(metrics, ReportJsonOptions);
            if (string.Equals(options.OutputPath, "-", StringComparison.Ordinal))
            {
                await output.WriteLineAsync(json);
                return 0;
            }

            string fullPath = Path.GetFullPath(options.OutputPath);
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                _ = Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(fullPath, json + Environment.NewLine, cancellationToken);
            await output.WriteLineAsync($"Внутренний отчёт по метрикам: {fullPath}");
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await error.WriteLineAsync($"Не удалось построить отчёт по метрикам: {exception.Message}");
            return 1;
        }
    }

    private static JsonSerializerOptions CreateReportJsonOptions()
    {
        JsonSerializerOptions options = new(ApiJson.Options)
        {
            WriteIndented = true,
        };
        return options;
    }
}