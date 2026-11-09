using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChatApi.Serialization;

/// <summary>
///  Единые настройки JSON для HTTP-ответов и идемпотентности.
/// </summary>
public static class ApiJson
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    public static void Configure(JsonSerializerOptions options)
    {
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.Converters.Add(new UtcDateTimeOffsetConverter());
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web);
        Configure(options);
        return options;
    }
}