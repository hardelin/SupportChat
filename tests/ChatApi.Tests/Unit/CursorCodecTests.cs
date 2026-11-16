using System.Text;

using ChatApi.Application;
using ChatApi.Domain;

using Microsoft.AspNetCore.WebUtilities;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class CursorCodecTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(20)]
    public void EncodeAndDecode_RoundTripsOffset(int offset)
    {
        string cursor = CursorCodec.Encode(offset);

        int actual = CursorCodec.Decode(cursor);

        Assert.Equal(offset, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Decode_ReturnsZeroWithoutCursor(string? cursor)
    {
        int actual = CursorCodec.Decode(cursor);

        Assert.Equal(0, actual);
    }

    [Fact]
    public void Decode_RejectsNegativeOffset()
    {
        string cursor = EncodeJson("""{"Offset":-1}""");

        ApiException exception = Assert.Throws<ApiException>(() => CursorCodec.Decode(cursor));

        Assert.Equal("validation-error", exception.Code);
        Assert.Equal("cursor", Assert.Single(exception.Details!).Field);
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