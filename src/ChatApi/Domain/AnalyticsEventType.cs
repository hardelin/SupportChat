namespace ChatApi.Domain;

/// <summary>
///  События журнала аналитики.
/// </summary>
public enum AnalyticsEventType
{
    /// <summary>
    ///  Диалог создан посетителем.
    /// </summary>
    ConversationCreated,

    /// <summary>
    ///  Диалог взят оператором в работу.
    /// </summary>
    ConversationTaken,

    /// <summary>
    ///  Отправлено сообщение.
    /// </summary>
    MessageSent,

    /// <summary>
    ///  Диалог закрыт.
    /// </summary>
    ConversationClosed,

    /// <summary>
    ///  Оставлена оценка CSAT.
    /// </summary>
    RatingSubmitted,
}