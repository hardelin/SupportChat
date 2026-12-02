using System.Text;

using ChatApi.Application;
using ChatApi.Domain;

using Microsoft.AspNetCore.WebUtilities;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class CursorCodecTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset UpdatedAt = new(2026, 1, 1, 11, 0, 0, TimeSpan.Zero);
    private static readonly Guid ConversationId = Guid.Parse("6f1c2d7a-8b4d-4c1e-9a6f-2d3e4f5a6b7c");

    [Theory]
    [InlineData(ConversationCursor.WaitingGroup)]
    [InlineData(ConversationCursor.OtherGroup)]
    public void EncodeAndDecode_RoundTripsCursor(int group)
    {
        ConversationCursor cursor = new(group, CreatedAt, UpdatedAt, ConversationId);

        ConversationCursor? actual = CursorCodec.Decode(CursorCodec.Encode(cursor));

        Assert.Equal(cursor, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Decode_ReturnsNullWithoutCursor(string? cursor)
    {
        Assert.Null(CursorCodec.Decode(cursor));
    }

    [Fact]
    public void Decode_RejectsUnknownGroup()
    {
        string cursor = EncodeJson(
            $$"""{"Group":2,"CreatedAt":"{{CreatedAt:O}}","UpdatedAt":"{{UpdatedAt:O}}","Id":"{{ConversationId:D}}"}""");

        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(cursor));

        Assert.Equal("validation-error", exception.Code);
        Assert.Equal("cursor", Assert.Single(exception.Details!).Field);
    }

    [Fact]
    public void Decode_RejectsEmptyConversationId()
    {
        string cursor = EncodeJson(
            $$"""{"Group":0,"CreatedAt":"{{CreatedAt:O}}","UpdatedAt":"{{UpdatedAt:O}}","Id":"{{Guid.Empty:D}}"}""");

        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(cursor));

        Assert.Equal("validation-error", exception.Code);
    }

    [Fact]
    public void Decode_RejectsNullPayload()
    {
        string cursor = EncodeJson("null");

        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(cursor));

        Assert.Equal("validation-error", exception.Code);
    }

    [Theory]
    [InlineData("not-base64!")]
    [InlineData("%%%")]
    public void Decode_RejectsMalformedBase64(string cursor)
    {
        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(cursor));

        Assert.Equal("validation-error", exception.Code);
    }

    [Fact]
    public void Decode_RejectsTooLongCursor()
    {
        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(new string('a', 513)));

        Assert.Equal("validation-error", exception.Code);
    }

    private static string EncodeJson(string json) =>
        WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(json));
}