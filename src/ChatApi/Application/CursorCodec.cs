using System.Text.Json;

using ChatApi.Domain;

using Microsoft.AspNetCore.WebUtilities;

namespace ChatApi.Application;

/// <summary>
///  Непрозрачный курсор пагинации списка диалогов.
/// </summary>
public static class CursorCodec
{
    public static string Encode(int offset)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(new CursorPayload(offset));
        return WebEncoders.Base64UrlEncode(json);
    }

    public static int Decode(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return 0;
        }

        if (cursor.Length > 512)
        {
            throw ApiException.Validation("cursor", "Некорректный курсор.");
        }

        try
        {
            byte[] json = WebEncoders.Base64UrlDecode(cursor);
            CursorPayload? payload = JsonSerializer.Deserialize<CursorPayload>(json);
            if (payload is null || payload.Offset < 0)
            {
                throw ApiException.Validation("cursor", "Некорректный курсор.");
            }

            return payload.Offset;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            throw ApiException.Validation("cursor", "Некорректный курсор.");
        }
    }

    private sealed record CursorPayload(int Offset);
}