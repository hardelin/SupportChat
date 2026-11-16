namespace ChatApi.Domain;

/// <summary>
///  Тип участника запроса.
/// </summary>
public enum ActorType
{
    /// <summary>
    ///  Оператор поддержки.
    /// </summary>
    Operator,

    /// <summary>
    ///  Посетитель сайта.
    /// </summary>
    Visitor,
}