using DotnetSvelte.Core.Cache;
using StackExchange.Redis;

namespace DotnetSvelte.Core.RateLimit;

/// <summary>
/// A fixed-window counter. It <b>fails open</b>: when Redis is unreachable every call answers <c>null</c> ("unknown")
/// and the caller lets the request through, so a Redis outage never locks users out (soft-degrading, like the cache).
/// Callers check first and count afterwards, so only real events (a wrong password) use the budget.
/// </summary>
public interface IRateLimiter
{
    /// <summary>The count in the current window, 0 when none, or null when the limiter is unavailable.</summary>
    Task<int?> CountAsync(string key);

    /// <summary>Adds one to the window (opening it when needed) and returns the new count, or null when unavailable.</summary>
    Task<int?> HitAsync(string key, TimeSpan window);
}

public sealed class RedisRateLimiter(RedisConnection redis, ILogger<RedisRateLimiter> log) : IRateLimiter
{
    /// <summary>
    /// Opening a window used to be <c>INCR</c> followed by a separate <c>EXPIRE</c>. Anything that interrupted the pair
    /// (a timeout, a dropped connection, a restart) left a counter with no expiry, which never rolls over again: that
    /// identity or address is then locked out for good. One script makes the pair atomic in a single round trip, and
    /// the <c>PTTL</c> check repairs a key that is already stuck without one.
    /// </summary>
    internal const string HitScript = """
        local n = redis.call('INCR', KEYS[1])
        if n == 1 or redis.call('PTTL', KEYS[1]) < 0 then
          redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        return n
        """;

    public async Task<int?> CountAsync(string key)
    {
        try
        {
            var value = await (await redis.GetDatabaseAsync()).StringGetAsync(Key(key));
            return value.HasValue ? (int)value : 0;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or InvalidCastException)
        {
            log.LogWarning("rate limiter unavailable ({Message}); allowing {Key}", ex.Message, key);
            return null;
        }
    }

    public async Task<int?> HitAsync(string key, TimeSpan window)
    {
        try
        {
            var db = await redis.GetDatabaseAsync();
            var count = await db.ScriptEvaluateAsync(HitScript, [Key(key)], [(long)window.TotalMilliseconds]);
            return (int)count;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or InvalidCastException)
        {
            log.LogWarning("rate limiter unavailable ({Message}); not counting {Key}", ex.Message, key);
            return null;
        }
    }

    private static string Key(string key) => $"foxg:rl:{key}";
}

/// <summary>Single-process limiter for tests and for running without Redis. Windows follow the supplied clock.</summary>
public sealed class InMemoryRateLimiter(TimeProvider time) : IRateLimiter
{
    private readonly Dictionary<string, (int Count, DateTimeOffset Until)> _windows = [];
    private readonly object _gate = new();

    /// <summary>Set to simulate Redis being down: every call answers null.</summary>
    public bool Unavailable { get; set; }

    public Task<int?> CountAsync(string key)
    {
        if (Unavailable) return Task.FromResult<int?>(null);
        lock (_gate)
            return Task.FromResult<int?>(_windows.TryGetValue(key, out var w) && w.Until > time.GetUtcNow() ? w.Count : 0);
    }

    public Task<int?> HitAsync(string key, TimeSpan window)
    {
        if (Unavailable) return Task.FromResult<int?>(null);
        lock (_gate)
        {
            var now = time.GetUtcNow();
            if (_windows.TryGetValue(key, out var current) && current.Until > now)
            {
                _windows[key] = (current.Count + 1, current.Until);
                return Task.FromResult<int?>(current.Count + 1);
            }

            _windows[key] = (1, now + window);
            return Task.FromResult<int?>(1);
        }
    }

    public void Clear()
    {
        lock (_gate) _windows.Clear();
    }
}
