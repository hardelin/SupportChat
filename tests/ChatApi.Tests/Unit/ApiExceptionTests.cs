using ChatApi.Domain;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class ApiExceptionTests
{
    [Fact]
    public void DefaultConstructor_CreatesInternalError()
    {
        ApiException exception = new();

        Assert.Equal(500, exception.StatusCode);
        Assert.Equal("internal-error", exception.Code);
        Assert.Null(exception.Details);
        Assert.Null(exception.RetryAfterSeconds);
    }

    [Fact]
    public void MessageConstructor_CreatesInternalErrorWithMessage()
    {
        ApiException exception = new("Сбой");

        Assert.Equal(500, exception.StatusCode);
        Assert.Equal("internal-error", exception.Code);
        Assert.Equal("Сбой", exception.Message);
    }

    [Fact]
    public void InnerExceptionConstructor_PreservesInnerException()
    {
        InvalidOperationException inner = new("Причина");
        ApiException exception = new("Сбой", inner);

        Assert.Equal(500, exception.StatusCode);
        Assert.Equal("internal-error", exception.Code);
        Assert.Same(inner, exception.InnerException);
    }

    [Fact]
    public void Validation_WithSingleField_ReturnsDetails()
    {
        ApiException exception = ApiException.Validation("text", "Обязательное поле.");

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("validation-error", exception.Code);
        FieldError error = Assert.Single(exception.Details!);
        Assert.Equal("text", error.Field);
    }

    [Fact]
    public void Validation_WithManyFields_ReturnsAllDetails()
    {
        FieldError[] details =
        [
            new("text", "Обязательное поле."),
            new("score", "Неверная оценка."),
        ];

        ApiException exception = ApiException.Validation(details);

        Assert.Equal(2, exception.Details!.Count);
    }

    [Theory]
    [InlineData("unauthorized", 401)]
    [InlineData("forbidden", 403)]
    [InlineData("not-found", 404)]
    public void StaticFactories_SetExpectedStatusCode(string code, int statusCode)
    {
        ApiException exception = code switch
        {
            "unauthorized" => ApiException.Unauthorized(),
            "forbidden" => ApiException.Forbidden(),
            _ => ApiException.NotFound(),
        };

        Assert.Equal(statusCode, exception.StatusCode);
        Assert.Equal(code, exception.Code);
    }

    [Fact]
    public void Conflict_SetsStatusAndMessage()
    {
        ApiException exception = ApiException.Conflict("Конфликт.");

        Assert.Equal(409, exception.StatusCode);
        Assert.Equal("conflict", exception.Code);
        Assert.Equal("Конфликт.", exception.Message);
    }

    [Fact]
    public void RateLimited_SetsRetryAfter()
    {
        ApiException exception = ApiException.RateLimited(42);

        Assert.Equal(429, exception.StatusCode);
        Assert.Equal("rate-limited", exception.Code);
        Assert.Equal(42, exception.RetryAfterSeconds);
    }
}