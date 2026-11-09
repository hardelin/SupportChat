namespace ChatApi.Domain;

public sealed record Actor(
    ActorType Type,
    Guid? OperatorId,
    string? OperatorName,
    Guid? SessionId,
    Guid? VisitorConversationId)
{
    public static Actor ForOperator(Guid operatorId, string operatorName, Guid sessionId) =>
        new(ActorType.Operator, operatorId, operatorName, sessionId, null);

    public static Actor ForVisitor(Guid conversationId) =>
        new(ActorType.Visitor, null, null, null, conversationId);
}