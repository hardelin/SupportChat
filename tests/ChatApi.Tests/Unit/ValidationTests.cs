using ChatApi.Domain;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class ValidationTests
{
    [Theory]
    [InlineData("  hello  ", "hello")]
    [InlineData("a", "a")]
    [InlineData("  многострочный\nтекст  ", "многострочный\nтекст")]
    public void RequiredText_ReturnsTrimmedValue(string? value, string expected)
    {
        string actual = Validation.RequiredText(value, "text", 100);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RequiredText_RejectsEmptyValue(string? value)
    {
        ApiException exception = Assert.Throws<ApiException>(
            () => Validation.RequiredText(value, "text", 100));

        AssertValidation(exception, "text");
    }

    [Fact]
    public void RequiredText_RejectsTooLongValue()
    {
        ApiException exception = Assert.Throws<ApiException>(
            () => Validation.RequiredText(new string('a', 11), "text", 10));

        AssertValidation(exception, "text");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("  заметка  ", "заметка")]
    public void OptionalText_ReturnsNullForEmptyValue(string? value, string? expected)
    {
        string? actual = Validation.OptionalText(value, "comment", 100);

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void OptionalText_RejectsTooLongValue()
    {
        ApiException exception = Assert.Throws<ApiException>(
            () => Validation.OptionalText(new string('a', 11), "comment", 10));

        AssertValidation(exception, "comment");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("https://shop.example.com/checkout", "https://shop.example.com/checkout")]
    [InlineData("http://example.com", "http://example.com")]
    public void SourceUrl_ReturnsNullOrAbsoluteHttpUrl(string? value, string? expected)
    {
        string? actual = Validation.SourceUrl(value);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("/relative/path")]
    [InlineData("ftp://example.com/file")]
    [InlineData("javascript:alert(1)")]
    public void SourceUrl_RejectsNonHttpUrl(string value)
    {
        ApiException exception = Assert.Throws<ApiException>(() => Validation.SourceUrl(value));

        AssertValidation(exception, "sourceUrl");
    }

    [Fact]
    public void SourceUrl_RejectsTooLongUrl()
    {
        string value = "https://example.com/" + new string('a', 2048);

        ApiException exception = Assert.Throws<ApiException>(() => Validation.SourceUrl(value));

        AssertValidation(exception, "sourceUrl");
    }

    [Theory]
    [InlineData("  Anna.Petrova@Example.COM  ", "anna.petrova@example.com")]
    [InlineData("a@b", "a@b")]
    public void Email_NormalizesAddress(string value, string expected)
    {
        string actual = Validation.Email(value);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("no-at-sign")]
    public void Email_RejectsInvalidAddress(string? value)
    {
        ApiException exception = Assert.Throws<ApiException>(() => Validation.Email(value));

        AssertValidation(exception, "email");
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("sufficiently-long-password")]
    public void Password_AcceptsAllowedLength(string value)
    {
        string actual = Validation.Password(value);

        Assert.Equal(value, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("       ")]
    public void Password_RejectsShortValue(string? value)
    {
        ApiException exception = Assert.Throws<ApiException>(() => Validation.Password(value));

        AssertValidation(exception, "password");
    }

    [Fact]
    public void Password_RejectsTooLongValue()
    {
        ApiException exception = Assert.Throws<ApiException>(
            () => Validation.Password(new string('a', 129)));

        AssertValidation(exception, "password");
    }

    [Theory]
    [InlineData("  Анна Петрова  ", "Анна Петрова")]
    [InlineData("Оператор", "Оператор")]
    public void DisplayName_TrimsValue(string value, string expected)
    {
        string actual = Validation.DisplayName(value);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Имя\u0001с управляющим символом")]
    public void DisplayName_RejectsInvalidValue(string? value)
    {
        ApiException exception = Assert.Throws<ApiException>(() => Validation.DisplayName(value));

        AssertValidation(exception, "displayName");
    }

    [Fact]
    public void DisplayName_RejectsTooLongValue()
    {
        ApiException exception = Assert.Throws<ApiException>(
            () => Validation.DisplayName(new string('a', 101)));

        AssertValidation(exception, "displayName");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 3)]
    [InlineData(5, 5)]
    public void Score_AcceptsRange(int value, short expected)
    {
        short actual = Validation.Score(value);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public void Score_RejectsOutOfRange(int? value)
    {
        ApiException exception = Assert.Throws<ApiException>(() => Validation.Score(value));

        AssertValidation(exception, "score");
    }

    private static void AssertValidation(ApiException exception, string expectedField)
    {
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("validation-error", exception.Code);
        FieldError error = Assert.Single(exception.Details!);
        Assert.Equal(expectedField, error.Field);
        Assert.NotEmpty(error.Issue);
    }
}