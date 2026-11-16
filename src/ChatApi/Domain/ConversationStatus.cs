namespace ChatApi.Domain;

/// <summary>
///  Состояние диалога.
/// </summary>
public enum ConversationStatus
{
    /// <summary>
    ///  Ожидает оператора.
    /// </summary>
    Waiting,

    /// <summary>
    ///  В работе у оператора.
    /// </summary>
    Active,

    /// <summary>
    ///  Закрыт.
    /// </summary>
    Closed,
}