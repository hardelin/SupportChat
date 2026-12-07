namespace ChatApi.Domain;

/// <summary>
///  Проверки входных значений. Тексты обрезаются по краям до проверки длины.
/// </summary>
public static class Validation
{
    public static string RequiredText(string? value, string field, int maxLength)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw ApiException.Validation(field, "Обязательное поле.");
        }

        if (text.Length > maxLength)
        {
            throw ApiException.Validation(field, $"Не более {maxLength} символов.");
        }

        return text;
    }

    public static string? OptionalText(string? value, string field, int maxLength)
    {
        string text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        if (text.Length > maxLength)
        {
            throw ApiException.Validation(field, $"Не более {maxLength} символов.");
        }

        return text;
    }

    public static string? SourceUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string url = value.Trim();
        if (url.Length > 2048
            || !Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
        {
            throw ApiException.Validation("sourceUrl", "Ожидается абсолютный URL http(s) до 2048 символов.");
        }

        return url;
    }

    public static string Email(string? value)
    {
        string email = (value ?? string.Empty).Trim().ToLowerInvariant();
        if (email.Length is < 3 or > 254 || !email.Contains('@', StringComparison.Ordinal))
        {
            throw ApiException.Validation("email", "Введите корректный адрес почты.");
        }

        return email;
    }

    public static string Password(string? value)
    {
        string password = value ?? string.Empty;
        if (password.Length is < 8 or > 128)
        {
            throw ApiException.Validation("password", "Пароль должен содержать от 8 до 128 символов.");
        }

        return password;
    }

    public static string DisplayName(string? value)
    {
        string name = RequiredText(value, "displayName", 100);
        foreach (char character in name)
        {
            if (char.IsControl(character))
            {
                throw ApiException.Validation("displayName", "Имя не должно содержать управляющих символов.");
            }
        }

        return name;
    }

    public static short Score(int? value)
    {
        if (value is null or < 1 or > 5)
        {
            throw ApiException.Validation("score", "Оценка должна быть целым числом от 1 до 5.");
        }

        return (short)value.Value;
    }
}