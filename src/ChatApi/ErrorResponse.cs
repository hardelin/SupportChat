using System.Text.Json.Serialization;

namespace ChatApi;

public sealed record ErrorResponse(string Code, string Message)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyCollection<FieldError>? Details { get; init; }
}