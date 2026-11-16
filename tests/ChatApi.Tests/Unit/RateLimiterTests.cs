using ChatApi.Application;

using Xunit;

namespace ChatApi.Tests.Unit;

public sealed class RateLimiterTests
{
    [Fact]
    public void TryAcquire_AllowsRequestsUpToLimit()
    {
        RateLimiter limiter = new();

        Assert.True(limiter.TryAcquire("key", 3, TimeSpan.FromMinutes(1), out _));
        Assert.True(limiter.TryAcquire("key", 3, TimeSpan.FromMinutes(1), out _));
        Assert.True(limiter.TryAcquire("key", 3, TimeSpan.FromMinutes(1), out _));
    }

    [Fact]
    public void TryAcquire_RejectsRequestAboveLimitAndReportsRetryAfter()
    {
        RateLimiter limiter = new();
        _ = limiter.TryAcquire("key", 1, TimeSpan.FromMinutes(1), out _);

        bool acquired = limiter.TryAcquire("key", 1, TimeSpan.FromMinutes(1), out int retryAfterSeconds);

        Assert.False(acquired);
        Assert.InRange(retryAfterSeconds, 1, 60);
    }

    [Fact]
    public void TryAcquire_KeepsSeparateWindowsPerKey()
    {
        RateLimiter limiter = new();
        _ = limiter.TryAcquire("first", 1, TimeSpan.FromMinutes(1), out _);

        Assert.True(limiter.TryAcquire("second", 1, TimeSpan.FromMinutes(1), out _));
    }

    [Fact]
    public async Task TryAcquire_ResetsWindowAfterExpiration()
    {
        RateLimiter limiter = new();
        _ = limiter.TryAcquire("key", 1, TimeSpan.FromMilliseconds(50), out _);

        await Task.Delay(TimeSpan.FromMilliseconds(120));

        Assert.True(limiter.TryAcquire("key", 1, TimeSpan.FromMilliseconds(50), out _));
    }

    [Fact]
    public void Cleanup_KeepsActiveWindows()
    {
        RateLimiter limiter = new();
        _ = limiter.TryAcquire("key", 1, TimeSpan.FromMinutes(1), out _);

        limiter.Cleanup();

        Assert.False(limiter.TryAcquire("key", 1, TimeSpan.FromMinutes(1), out _));
    }
}