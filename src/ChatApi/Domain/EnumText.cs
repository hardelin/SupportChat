namespace ChatApi.Domain;

/// <summary>
///  Преобразует доменные перечисления в строки PostgreSQL и обратно.
/// </summary>
public static class EnumText
{
    public static string ToDb(this ConversationStatus value) => value switch
    {
        ConversationStatus.Waiting => "waiting",
        ConversationStatus.Active => "active",
        ConversationStatus.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string ToDb(this ResolutionType value) => value switch
    {
        ResolutionType.Operator => "operator",
        ResolutionType.KnowledgeBase => "knowledge-base",
        ResolutionType.Unresolved => "unresolved",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string ToDb(this MessageAuthorType value) => value switch
    {
        MessageAuthorType.Visitor => "visitor",
        MessageAuthorType.Operator => "operator",
        MessageAuthorType.System => "system",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static string ToDb(this AnalyticsEventType value) => value switch
    {
        AnalyticsEventType.ConversationCreated => "conversation_created",
        AnalyticsEventType.ConversationTaken => "conversation_taken",
        AnalyticsEventType.MessageSent => "message_sent",
        AnalyticsEventType.ConversationClosed => "conversation_closed",
        AnalyticsEventType.RatingSubmitted => "rating_submitted",
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static ConversationStatus ParseStatus(string value) => value switch
    {
        "waiting" => ConversationStatus.Waiting,
        "active" => ConversationStatus.Active,
        "closed" => ConversationStatus.Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static ResolutionType ParseResolution(string value) => value switch
    {
        "operator" => ResolutionType.Operator,
        "knowledge-base" => ResolutionType.KnowledgeBase,
        "unresolved" => ResolutionType.Unresolved,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };

    public static MessageAuthorType ParseAuthorType(string value) => value switch
    {
        "visitor" => MessageAuthorType.Visitor,
        "operator" => MessageAuthorType.Operator,
        "system" => MessageAuthorType.System,
        _ => throw new ArgumentOutOfRangeException(nameof(value), value, null),
    };
}