using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.RateLimit;
using Microsoft.Extensions.Logging;

namespace DotnetSvelte.Tests;

public sealed class CapturingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];
    public List<object?> Scopes { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull
    {
        Scopes.Add(state);
        return null;
    }

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Entries.Add((logLevel, formatter(state, exception)));
}

public sealed class TestClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Redis that is not there: the cache and the limiter must degrade, loudly once, never throw.</summary>
public class CacheTests
{
    // Port 1 refuses at once, so every command fails fast (BacklogPolicy.FailFast) instead of hanging.
    private static RedisConnection NoRedis() => new(new Settings { RedisHost = "127.0.0.1", RedisPort = 1 });

    [Fact]
    public async Task ARedisOutage_IsALoggedOnceMissAndNeverAnException()
    {
        var log = new CapturingLogger<RedisCache>();
        var cache = new RedisCache(NoRedis(), log);

        Assert.Null(await cache.GetAsync<List<string>>("k"));
        Assert.Null(await cache.GetAsync<List<string>>("k"));
        await cache.SetAsync("k", new List<string> { "v" }, TimeSpan.FromSeconds(5));
        await cache.DeleteAsync("k");

        Assert.Single(log.Entries, e => e.Message.StartsWith("cache get failed"));
        // The delete leaves stale keys behind, so it is always reported (and the get/set after it stay quiet).
        Assert.Single(log.Entries, e => e.Message.Contains("stay stale"));
        Assert.DoesNotContain(log.Entries, e => e.Message.StartsWith("cache set failed"));
    }

    [Fact]
    public async Task TheRateLimiter_FailsOpenWhenRedisIsDown()
    {
        var limiter = new RedisRateLimiter(NoRedis(), new CapturingLogger<RedisRateLimiter>());

        Assert.Null(await limiter.CountAsync("k"));
        Assert.Null(await limiter.HitAsync("k", TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void TheHitScriptOpensTheWindowAtomicallyAndRepairsAKeyWithoutATtl()
    {
        // One script, so INCR and the expiry cannot be separated; PTTL < 0 repairs a counter that lost its TTL.
        Assert.Contains("INCR", RedisRateLimiter.HitScript);
        Assert.Contains("PEXPIRE", RedisRateLimiter.HitScript);
        Assert.Contains("PTTL", RedisRateLimiter.HitScript);
    }

    [Fact]
    public async Task InMemoryLimiter_CountsInsideAWindowAndRollsOver()
    {
        var clock = new TestClock();
        var limiter = new InMemoryRateLimiter(clock);

        Assert.Equal(0, await limiter.CountAsync("k"));
        Assert.Equal(1, await limiter.HitAsync("k", TimeSpan.FromMinutes(1)));
        Assert.Equal(2, await limiter.HitAsync("k", TimeSpan.FromMinutes(1)));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(0, await limiter.CountAsync("k"));
        Assert.Equal(1, await limiter.HitAsync("k", TimeSpan.FromMinutes(1)));
    }
}
