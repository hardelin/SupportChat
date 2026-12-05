using System.Globalization;

namespace ChatApi.Presentation;

/// <summary>
///  Параметры внутреннего отчёта по метрикам: период и файл назначения.
/// </summary>
public sealed record MetricsReportOptions(DateTimeOffset From, DateTimeOffset To, string OutputPath)
{
    private const string ReportFlag = "--metrics-report";
    private const string FromOption = "--from";
    private const string ToOption = "--to";
    private const string OutputOption = "--output";
    private const int DefaultPeriodDays = 30;
    private const string DefaultOutputPath = "metrics-report.json";

    private static readonly string[] KnownOptions =
    [
        ReportFlag,
        FromOption,
        ToOption,
        OutputOption,
    ];

    public static bool IsRequested(IReadOnlyList<string> args)
    {
        for (int index = 0; index < args.Count; index++)
        {
            if (string.Equals(args[index], ReportFlag, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryParse(
        IReadOnlyList<string> args,
        out MetricsReportOptions? options,
        out string? error)
    {
        options = null;
        error = ValidateKnownOptions(args);
        if (error is not null)
        {
            return false;
        }

        if (!TryGetValue(args, FromOption, out string? fromValue, out error)
            || !TryGetValue(args, ToOption, out string? toValue, out error)
            || !TryGetValue(args, OutputOption, out string? outputValue, out error))
        {
            return false;
        }

        if (!TryParseDate(fromValue, FromOption, out DateOnly fromDate, out error)
            || !TryParseDate(toValue, ToOption, out DateOnly toDate, out error))
        {
            return false;
        }

        DateOnly today = DateOnly.FromDateTime(DateTime.UtcNow);
        toDate = toValue is null ? today : toDate;
        fromDate = fromValue is null ? toDate.AddDays(-(DefaultPeriodDays - 1)) : fromDate;

        if (toDate == DateOnly.MaxValue)
        {
            error = $"Опция {ToOption} не может быть последним днём календаря.";
            return false;
        }

        DateTimeOffset from = new(fromDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        DateTimeOffset to = new(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        if (from >= to)
        {
            error = "Начало периода должно быть не позже конца.";
            return false;
        }

        string outputPath = string.IsNullOrWhiteSpace(outputValue) ? DefaultOutputPath : outputValue.Trim();
        options = new MetricsReportOptions(from, to, outputPath);
        return true;
    }

    private static string? ValidateKnownOptions(IReadOnlyList<string> args)
    {
        for (int index = 0; index < args.Count; index++)
        {
            string argument = args[index];
            if (!argument.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            bool known = false;
            for (int knownIndex = 0; knownIndex < KnownOptions.Length; knownIndex++)
            {
                if (string.Equals(argument, KnownOptions[knownIndex], StringComparison.Ordinal))
                {
                    known = true;
                    break;
                }
            }

            if (!known)
            {
                return $"Неизвестная опция отчёта: {argument}.";
            }
        }

        return null;
    }

    private static bool TryGetValue(
        IReadOnlyList<string> args,
        string name,
        out string? value,
        out string? error)
    {
        value = null;
        error = null;
        for (int index = 0; index < args.Count; index++)
        {
            if (!string.Equals(args[index], name, StringComparison.Ordinal))
            {
                continue;
            }

            if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Опция {name} требует значение.";
                return false;
            }

            value = args[index + 1];
            return true;
        }

        return true;
    }

    private static bool TryParseDate(
        string? value,
        string optionName,
        out DateOnly date,
        out string? error)
    {
        date = default;
        error = null;
        if (value is null)
        {
            return true;
        }

        if (DateOnly.TryParseExact(
            value,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date))
        {
            return true;
        }

        error = $"Опция {optionName} ожидает дату в формате yyyy-MM-dd.";
        return false;
    }
}