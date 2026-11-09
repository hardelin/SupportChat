namespace ChatApi.Application;

public sealed record CachedResponse(int StatusCode, string Body, Guid? ActorId);