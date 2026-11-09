namespace ChatApi.Application;

public sealed record IdempotencyHandle(byte[] KeyHash, byte[] RequestHash, CachedResponse? Cached);