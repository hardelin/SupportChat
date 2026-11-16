namespace ChatApi.Domain;

/// <summary>
///  Автор сообщения в диалоге.
/// </summary>
public enum MessageAuthorType
{
    /// <summary>
    ///  Посетитель сайта.
    /// </summary>
    Visitor,

    /// <summary>
    ///  Оператор поддержки.
    /// </summary>
    Operator,

    /// <summary>
    ///  Системное сообщение.
    /// </summary>
    System,
}