using System.Reflection;

using ChatApi.Data;

using Npgsql;

namespace ChatApi.Application;

/// <summary>
///  Создаёт схему support_chat при первом запуске и наполняет справочники.
/// </summary>
public sealed class DatabaseInitializer(
    Database database,
    PasswordHasher passwordHasher,
    IConfiguration configuration,
    ILogger<DatabaseInitializer> logger)
{
    private const string SchemaResourceName = "ChatApi.schema.sql";

    private static readonly SeedArticle[] SeedArticles =
    [
        new(
            "email-confirmation-code",
            "Не приходит код подтверждения",
            "Что делать, если письмо с кодом подтверждения не пришло в течение 5 минут.",
            "https://shop.example.com/help/email-confirmation-code",
            """
            ## Проверьте папку «Спам»

            1. Откройте папку «Спам» или «Нежелательная почта».
            2. Найдите письмо от `noreply@shop.example.com`.
            3. Отметьте его как «Не спам».

            ## Запросите код повторно

            Если письма нет и в «Спаме», подождите 60 секунд и запросите код ещё раз.
            Старый код при этом перестаёт действовать.

            ## Проверьте адрес

            Убедитесь, что код отправлен на ту почту, которая указана в профиле.
            Если адрес изменился, обновите его в настройках аккаунта.
            """),
        new(
            "reset-password",
            "Как восстановить пароль",
            "Пошаговая инструкция по сбросу пароля и входу в личный кабинет.",
            "https://shop.example.com/help/reset-password",
            """
            ## Сброс через почту

            1. На странице входа нажмите «Забыли пароль?».
            2. Укажите адрес почты, привязанный к аккаунту.
            3. Перейдите по ссылке из письма в течение 30 минут.
            4. Придумайте новый пароль длиной не менее 8 символов.

            Если письмо не пришло, проверьте папку «Спам» и запросите ссылку повторно.
            """),
        new(
            "payment-declined",
            "Почему платёж отклонён",
            "Основные причины отказа банка при оплате заказа и способы их устранить.",
            "https://shop.example.com/help/payment-declined",
            """
            ## Причины отказа

            * Недостаточно средств на карте.
            * Банк требует подтверждение операции в приложении.
            * Истёк срок действия карты.
            * Превышен лимит на онлайн-покупки.

            ## Что сделать

            1. Проверьте баланс и лимиты в банковском приложении.
            2. Подтвердите операцию, если банк прислал запрос.
            3. Попробуйте другую карту или повторите оплату позже.

            Деньги за отклонённый платёж не списываются. Если сумма всё же списалась,
            она вернётся автоматически в течение 3–5 рабочих дней.
            """),
        new(
            "delivery-status",
            "Как узнать статус доставки",
            "Где найти трек-номер заказа и как отследить посылку.",
            "https://shop.example.com/help/delivery-status",
            """
            ## Отслеживание заказа

            1. Откройте раздел «Мои заказы».
            2. Выберите нужный заказ.
            3. Скопируйте трек-номер и откройте ссылку перевозчика.

            Статус обновляется перевозчиком. Если посылка задержалась более чем на
            2 дня, напишите в поддержку — мы запросим информацию у службы доставки.
            """),
        new(
            "change-phone",
            "Как изменить номер телефона",
            "Изменение номера в профиле и подтверждение нового контакта.",
            "https://shop.example.com/help/change-phone",
            """
            ## Изменение номера

            1. Откройте настройки профиля.
            2. Нажмите «Изменить номер телефона».
            3. Введите новый номер и код из СМС.
            4. Сохраните изменения.

            Если СМС не приходит, проверьте, что номер указан в международном формате
            и на телефоне есть сеть. После пяти неудачных попыток изменение блокируется
            на 24 часа.
            """),
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await WaitForDatabaseAsync(cancellationToken);

        await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
        if (!await SchemaExistsAsync(connection, cancellationToken))
        {
            logger.LogInformation("Схема support_chat не найдена. Применяю physical-schema.sql.");
            string script = await ReadSchemaAsync(cancellationToken);
            await using NpgsqlCommand command = new(script, connection);
            await command.ExecuteNonQueryAsync(cancellationToken);
            logger.LogInformation("Схема support_chat создана.");
        }
        else
        {
            logger.LogInformation("Схема support_chat уже существует. DDL пропущен.");
        }

        await SeedOperatorAsync(connection, cancellationToken);
        await SeedArticlesAsync(connection, cancellationToken);
    }

    private async Task WaitForDatabaseAsync(CancellationToken cancellationToken)
    {
        int attempts = Math.Max(1, configuration.GetValue("Database:StartupAttempts", 20));
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await using NpgsqlConnection connection = await database.OpenAsync(cancellationToken);
                return;
            }
            catch (NpgsqlException exception) when (attempt < attempts)
            {
                logger.LogWarning(
                    "PostgreSQL пока недоступен (попытка {Attempt} из {Attempts}): {Message}",
                    attempt,
                    attempts,
                    exception.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
        }
    }

    private static async Task<bool> SchemaExistsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT EXISTS (
                SELECT 1
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname = 'support_chat' AND c.relname = 'conversations'
            )
            """;
        await using NpgsqlCommand command = new(sql, connection);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken) ?? false);
    }

    private static async Task<string> ReadSchemaAsync(CancellationToken cancellationToken)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(SchemaResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Встроенный ресурс {SchemaResourceName} не найден.");
        }

        using StreamReader reader = new(stream);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private async Task SeedOperatorAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        string? password = configuration["Seed:OperatorPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            // Пароль демо-оператора — секрет. Без явно заданного значения
            // оператор не создаётся, чтобы в репозитории не было учётных данных
            // по умолчанию.
            logger.LogInformation(
                "Демо-оператор не создан: переменная Seed:OperatorPassword не задана.");
            return;
        }

        string email = (configuration["Seed:OperatorEmail"] ?? "anna.petrova@example.com").Trim().ToLowerInvariant();
        string displayName = configuration["Seed:OperatorDisplayName"] ?? "Анна Петрова";

        const string sql = """
            INSERT INTO support_chat.operators (email, password_hash, display_name)
            VALUES (@email, @password_hash, @display_name)
            ON CONFLICT (email) DO NOTHING
            """;
        await using NpgsqlCommand command = new(sql, connection);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("password_hash", passwordHasher.Hash(password));
        command.Parameters.AddWithValue("display_name", displayName);
        int inserted = await command.ExecuteNonQueryAsync(cancellationToken);
        if (inserted > 0)
        {
            logger.LogInformation("Создан оператор {Email} из настроек запуска.", email);
        }
    }

    private async Task SeedArticlesAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        foreach (SeedArticle article in SeedArticles)
        {
            const string sql = """
                INSERT INTO support_chat.knowledge_articles
                    (slug, title, summary, url, body_markdown, is_published)
                VALUES
                    (@slug, @title, @summary, @url, @body_markdown, true)
                ON CONFLICT (slug) DO NOTHING
                """;
            await using NpgsqlCommand command = new(sql, connection);
            command.Parameters.AddWithValue("slug", article.Slug);
            command.Parameters.AddWithValue("title", article.Title);
            command.Parameters.AddWithValue("summary", article.Summary);
            command.Parameters.AddWithValue("url", article.Url);
            command.Parameters.AddWithValue("body_markdown", article.Body);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private sealed record SeedArticle(string Slug, string Title, string Summary, string Url, string Body);
}