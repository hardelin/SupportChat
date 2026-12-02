using System.Text.Json;

using ChatApi.Domain;

using Microsoft.AspNetCore.WebUtilities;

namespace ChatApi.Application;

/// <summary>
///  Непрозрачный курсор пагинации списка диалогов.
/// </summary>
public static class CursorCodec
{
    public static string Encode(ConversationCursor cursor)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(new CursorPayload(
            cursor.Group,
            cursor.CreatedAt,
            cursor.UpdatedAt,
            cursor.Id));
        return WebEncoders.Base64UrlEncode(json);
    }

    public static ConversationCursor? Decode(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return null;
        }

        if (cursor.Length > 512)
        {
            throw InvalidCursor();
        }

        try
        {
            byte[] json = WebEncoders.Base64UrlDecode(cursor);
            CursorPayload? payload = JsonSerializer.Deserialize<CursorPayload>(json);
            if (payload is null
                || (payload.Group != ConversationCursor.WaitingGroup
                    && payload.Group != ConversationCursor.OtherGroup)
                || payload.Id == Guid.Empty)
            {
                throw InvalidCursor();
            }

            return new ConversationCursor(payload.Group, payload.CreatedAt, payload.UpdatedAt, payload.Id);
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            throw InvalidCursor();
        }
    }

    private static ApiException InvalidCursor() =>
        ApiException.Validation("cursor", "Некорректный курсор.");

    private sealed record CursorPayload(
        int Group,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        Guid Id);
}