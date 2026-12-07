using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Xunit;

namespace ChatApi.Tests.Integration;

public abstract class ApiTestBase : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    protected ApiTestBase(IReadOnlyDictionary<string, string?>? factorySettings = null)
    {
        Factory = new ApiFactory(factorySettings);
        Client = Factory.CreateClient();
    }

    protected ApiFactory Factory { get; }

    protected HttpClient Client { get; }

    public void Dispose()
    {
        Client.Dispose();
        Factory.Dispose();
        GC.SuppressFinalize(this);
    }

    protected static string NewIdempotencyKey() => Guid.NewGuid().ToString("D");

    protected static void Authorize(HttpRequestMessage request, string? token)
    {
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    protected async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string path,
        string? token = null,
        object? body = null,
        string? idempotencyKey = null,
        string? rawJson = null)
    {
        using HttpRequestMessage request = new(method, path);
        Authorize(request, token);
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        if (rawJson is not null)
        {
            request.Content = new StringContent(rawJson, Encoding.UTF8, "application/json");
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return await Client.SendAsync(request, CancellationToken.None);
    }

    protected Task<HttpResponseMessage> GetAsync(string path, string? token = null) =>
        SendAsync(HttpMethod.Get, path, token);

    protected Task<HttpResponseMessage> CreateConversationRawAsync(
        string text,
        string? sourceUrl = null,
        string? idempotencyKey = null) =>
        SendAsync(
            HttpMethod.Post,
            "/v1/conversations",
            body: new { text, sourceUrl },
            idempotencyKey: idempotencyKey);

    protected async Task<ConversationCreatedDto> CreateConversationAsync(
        string text,
        string? sourceUrl = null,
        string? idempotencyKey = null)
    {
        using HttpResponseMessage response = await CreateConversationRawAsync(text, sourceUrl, idempotencyKey);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<ConversationCreatedDto>(response);
    }

    protected Task<HttpResponseMessage> LoginRawAsync(string email, string password) =>
        SendAsync(HttpMethod.Post, "/v1/operator-sessions", body: new { email, password });

    protected async Task<OperatorSessionDto> LoginAsync(
        string? email = null,
        string? password = null)
    {
        using HttpResponseMessage response = await LoginRawAsync(
            email ?? TestSettings.OperatorEmail,
            password ?? TestSettings.OperatorPassword);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<OperatorSessionDto>(response);
    }

    protected Task<HttpResponseMessage> SendMessageRawAsync(
        Guid conversationId,
        string? token,
        string text,
        string? idempotencyKey = null) =>
        SendAsync(
            HttpMethod.Post,
            $"/v1/conversations/{conversationId:D}/messages",
            token,
            new { text },
            idempotencyKey);

    protected async Task<MessageDto> SendMessageAsync(Guid conversationId, string? token, string text)
    {
        using HttpResponseMessage response = await SendMessageRawAsync(conversationId, token, text);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<MessageDto>(response);
    }

    protected Task<HttpResponseMessage> PatchConversationAsync(
        Guid conversationId,
        string? token,
        object body) =>
        SendAsync(HttpMethod.Patch, $"/v1/conversations/{conversationId:D}", token, body);

    protected Task<HttpResponseMessage> PutRatingAsync(
        Guid conversationId,
        string? token,
        int? score,
        string? comment = null) =>
        SendAsync(
            HttpMethod.Put,
            $"/v1/conversations/{conversationId:D}/rating",
            token,
            new { score, comment });

    protected async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        T? value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, CancellationToken.None);
        return Assert.IsType<T>(value);
    }

    protected async Task<ErrorDto> ReadErrorAsync(HttpResponseMessage response)
    {
        ErrorDto error = await ReadAsync<ErrorDto>(response);
        Assert.False(string.IsNullOrWhiteSpace(error.Code));
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        return error;
    }

    protected static void AssertStatus(HttpResponseMessage response, HttpStatusCode expected) =>
        Assert.Equal(expected, response.StatusCode);
}