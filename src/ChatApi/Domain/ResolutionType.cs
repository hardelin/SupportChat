namespace ChatApi.Domain;

/// <summary>
///  Итог закрытия диалога.
/// </summary>
public enum ResolutionType
{
    /// <summary>
    ///  Вопрос решён оператором.
    /// </summary>
    Operator,

    /// <summary>
    ///  Помогла статья базы знаний.
    /// </summary>
    KnowledgeBase,

    /// <summary>
    ///  Вопрос остался нерешённым.
    /// </summary>
    Unresolved,
}