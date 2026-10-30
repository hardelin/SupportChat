using ChatApi;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

// Регистрируем сервис чата, чтобы ASP.NET Core передал его в обработчики (Dependency Injection).
builder.Services.AddSingleton<ChatService>();

WebApplication app = builder.Build();

// Любая необработанная ошибка возвращается в едином формате Error из API.yaml.
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(
            new ErrorResponse("internal-error", "Внутренняя ошибка сервера."));
    });
});

// Демо-реализация: диалог не сохраняется, идентификаторы генерируются на каждый запрос.
app.MapPost("/v1/conversations", (CreateConversationRequest request, ChatService chatService) =>
{
    try
    {
        ConversationCreatedResponse created = chatService.CreateConversation(request.Text);
        return Results.Created($"/v1/conversations/{created.Conversation.Id}", created);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new ErrorResponse("validation-error", "Запрос не прошёл валидацию.")
        {
            Details = [new FieldError("text", exception.Message)],
        });
    }
});

app.MapPost(
    "/v1/conversations/{conversationId}/messages",
    (string conversationId, CreateMessageRequest request, ChatService chatService) =>
    {
        if (!Guid.TryParse(conversationId, out Guid id))
        {
            return Results.BadRequest(new ErrorResponse("validation-error", "Запрос не прошёл валидацию.")
            {
                Details = [new FieldError("conversation-id", "Идентификатор диалога должен быть UUID.")],
            });
        }

        try
        {
            MessageResponse message = chatService.ReceiveMessage(id, request.Text);
            return Results.Created($"/v1/conversations/{id}/messages/{message.Id}", message);
        }
        catch (ArgumentException exception)
        {
            return Results.BadRequest(new ErrorResponse("validation-error", "Запрос не прошёл валидацию.")
            {
                Details = [new FieldError("text", exception.Message)],
            });
        }
    });

app.Run();