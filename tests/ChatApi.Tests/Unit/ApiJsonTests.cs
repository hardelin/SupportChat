using System.Text.Json;

using ChatApi.Serialization;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class ApiJsonTests
{
    [Fact]
    public void Serialize_WritesUtcDateWithMillisecondsAndZ()
    {
        DateTimeOffset value = new(2026, 10, 30, 13, 15, 0, TimeSpan.FromHours(3));

        string json = JsonSerializer.Serialize(value, ApiJson.Options);

        Assert.Equal("\"2026-10-30T10:15:00.000Z\"", json);
    }

    [Fact]
    public void Deserialize_ReadsRfc3339Date()
    {
        DateTimeOffset actual = JsonSerializer.Deserialize<DateTimeOffset>(
            "\"2026-10-30T10:15:00Z\"",
            ApiJson.Options);

        Assert.Equal(new DateTimeOffset(2026, 10, 30, 10, 15, 0, TimeSpan.Zero), actual);
    }

    [Fact]
    public void Deserialize_RejectsNullDate()
    {
        Assert.Throws<JsonException>(
            () => JsonSerializer.Deserialize<DateTimeOffset>("null", ApiJson.Options));
    }

    [Fact]
    public void Serialize_OmitsNullProperties()
    {
        object value = new { text = "Привет", comment = (string?)null };

        string json = JsonSerializer.Serialize(value, ApiJson.Options);

        Assert.DoesNotContain("comment", json, StringComparison.Ordinal);
        Assert.Contains("\"text\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Configure_AddsConverterToCustomOptions()
    {
        JsonSerializerOptions options = new();

        ApiJson.Configure(options);

        Assert.Contains(options.Converters, converter => converter is UtcDateTimeOffsetConverter);
    }
}