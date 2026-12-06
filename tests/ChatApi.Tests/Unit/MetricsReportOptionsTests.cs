using ChatApi.Presentation;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class MetricsReportOptionsTests
{
    [Fact]
    public void Parse_WithoutPeriod_UsesDefaultMonthAndOutput()
    {
        bool parsed = MetricsReportOptions.TryParse(
            ["--metrics-report"],
            out MetricsReportOptions? options,
            out string? error);

        Assert.True(parsed);
        Assert.Null(error);
        MetricsReportOptions report = Assert.IsType<MetricsReportOptions>(options);
        Assert.Equal(TimeSpan.FromDays(30), report.To - report.From);
        Assert.Equal("metrics-report.json", report.OutputPath);
    }

    [Fact]
    public void Parse_WithPeriodAndOutput_UsesInclusiveDates()
    {
        bool parsed = MetricsReportOptions.TryParse(
            ["--metrics-report", "--from", "2026-11-01", "--to", "2026-11-30", "--output", "out/report.json"],
            out MetricsReportOptions? options,
            out string? error);

        Assert.True(parsed);
        Assert.Null(error);
        MetricsReportOptions report = Assert.IsType<MetricsReportOptions>(options);
        Assert.Equal(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), report.From);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), report.To);
        Assert.Equal("out/report.json", report.OutputPath);
    }

    [Fact]
    public void Parse_InvalidDate_ReturnsError()
    {
        bool parsed = MetricsReportOptions.TryParse(
            ["--metrics-report", "--from", "not-a-date"],
            out MetricsReportOptions? options,
            out string? error);

        Assert.False(parsed);
        Assert.Null(options);
        Assert.Contains("yyyy-MM-dd", error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnknownOption_ReturnsError()
    {
        bool parsed = MetricsReportOptions.TryParse(
            ["--metrics-report", "--form", "2026-11-01"],
            out MetricsReportOptions? options,
            out string? error);

        Assert.False(parsed);
        Assert.Null(options);
        Assert.Contains("--form", error ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public void IsRequested_DetectsReportFlag()
    {
        Assert.True(MetricsReportOptions.IsRequested(["--metrics-report"]));
        Assert.False(MetricsReportOptions.IsRequested(["--from", "2026-11-01"]));
    }
}