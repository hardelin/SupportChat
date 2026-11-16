using ChatApi.Application;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class PasswordHasherTests
{
    private static readonly PasswordHasher Hasher = new();
    private static readonly string EncodedHash = Hasher.Hash("correct-horse-battery");

    [Fact]
    public void Hash_UsesArgon2idFormat()
    {
        Assert.StartsWith("argon2id$19456$2$1$", EncodedHash, StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_AcceptsCorrectPassword()
    {
        Assert.True(Hasher.Verify("correct-horse-battery", EncodedHash));
    }

    [Theory]
    [InlineData("wrong-password")]
    [InlineData("Correct-Horse-Battery")]
    public void Verify_RejectsWrongPassword(string password)
    {
        Assert.False(Hasher.Verify(password, EncodedHash));
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain-text")]
    [InlineData("argon2id$19456$2")]
    [InlineData("argon2id$bad$2$1$c2FsdA==$aGFzaA==")]
    [InlineData("argon2id$19456$bad$1$c2FsdA==$aGFzaA==")]
    [InlineData("argon2id$19456$2$bad$c2FsdA==$aGFzaA==")]
    [InlineData("argon2id$19456$2$1$not-base64$aGFzaA==")]
    [InlineData("bcrypt$19456$2$1$c2FsdA==$aGFzaA==")]
    public void Verify_RejectsMalformedEncoding(string encoded)
    {
        Assert.False(Hasher.Verify("correct-horse-battery", encoded));
    }

    [Fact]
    public void Hash_ProducesDifferentSaltForEveryCall()
    {
        string other = Hasher.Hash("correct-horse-battery");

        Assert.NotEqual(EncodedHash, other);
        Assert.True(Hasher.Verify("correct-horse-battery", other));
    }
}