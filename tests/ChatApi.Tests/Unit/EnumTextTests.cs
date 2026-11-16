using ChatApi.Domain;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class EnumTextTests
{
    [Theory]
    [InlineData(ConversationStatus.Waiting, "waiting")]
    [InlineData(ConversationStatus.Active, "active")]
    [InlineData(ConversationStatus.Closed, "closed")]
    public void ConversationStatus_RoundTrips(ConversationStatus value, string text)
    {
        Assert.Equal(text, value.ToDb());
        Assert.Equal(value, EnumText.ParseStatus(text));
    }

    [Theory]
    [InlineData(ResolutionType.Operator, "operator")]
    [InlineData(ResolutionType.KnowledgeBase, "knowledge-base")]
    [InlineData(ResolutionType.Unresolved, "unresolved")]
    public void ResolutionType_RoundTrips(ResolutionType value, string text)
    {
        Assert.Equal(text, value.ToDb());
        Assert.Equal(value, EnumText.ParseResolution(text));
    }

    [Theory]
    [InlineData(MessageAuthorType.Visitor, "visitor")]
    [InlineData(MessageAuthorType.Operator, "operator")]
    [InlineData(MessageAuthorType.System, "system")]
    public void MessageAuthorType_RoundTrips(MessageAuthorType value, string text)
    {
        Assert.Equal(text, value.ToDb());
        Assert.Equal(value, EnumText.ParseAuthorType(text));
    }

    [Theory]
    [InlineData(AnalyticsEventType.ConversationCreated, "conversation_created")]
    [InlineData(AnalyticsEventType.ConversationTaken, "conversation_taken")]
    [InlineData(AnalyticsEventType.MessageSent, "message_sent")]
    [InlineData(AnalyticsEventType.ConversationClosed, "conversation_closed")]
    [InlineData(AnalyticsEventType.RatingSubmitted, "rating_submitted")]
    public void AnalyticsEventType_MapsToDatabaseValue(AnalyticsEventType value, string text)
    {
        Assert.Equal(text, value.ToDb());
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("")]
    [InlineData("WAITING")]
    public void ParseMethods_RejectUnknownValue(string value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EnumText.ParseStatus(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => EnumText.ParseResolution(value));
        Assert.Throws<ArgumentOutOfRangeException>(() => EnumText.ParseAuthorType(value));
    }

    [Fact]
    public void ToDb_RejectsUndefinedEnumValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ((ConversationStatus)99).ToDb());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((ResolutionType)99).ToDb());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((MessageAuthorType)99).ToDb());
        Assert.Throws<ArgumentOutOfRangeException>(() => ((AnalyticsEventType)99).ToDb());
    }
}