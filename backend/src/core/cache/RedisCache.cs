using System.Text.Json;
using DotnetSvelte.Core.Config;
using StackExchange.Redis;

namespace DotnetSvelte.Core.Cache;

/// <summary>JSON read-cache that never throws: any Redis failure degrades to a miss / no-op.</summary>
public sealed class RedisCache(RedisConnection redis, ILogger<RedisCache> log) : ICache
{
    // Degrading silently at Debug level meant a Redis outage looked like a healthy (if slower) stack in the default
    // logs. The first failure and the recovery are reported once each, so an outage is visible without a log storm.
    private int _degraded;

    public async Task<T?> GetAsync<T>(string key) where T : class
    {
        try
        {
            var raw = await (await redis.GetDatabaseAsync()).StringGetAsync(key);
            Recovered();
            return raw.IsNullOrEmpty ? null : JsonSerializer.Deserialize<T>((string)raw!, Json.Options);
        }
        catch (JsonException ex)
        {
            // A value written by an older shape of T: treat it as a miss, and say so, because it will keep happening
            // until the key expires or is written again.
            log.LogWarning("cache value at {Key} could not be read back ({Message}); treating it as a miss", key, ex.Message);
            return null;
        }
        catch (Exception ex)
        {
            Degraded("get", ex);
            return null;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan ttl) where T : class
    {
        try
        {
            var payload = JsonSerializer.Serialize(value, Json.Options);
            await (await redis.GetDatabaseAsync()).StringSetAsync(key, payload, ttl);
            Recovered();
        }
        catch (Exception ex)
        {
            Degraded("set", ex);
        }
    }

    public async Task DeleteAsync(params string[] keys)
    {
        if (keys.Length == 0) return;
        try
        {
            await (await redis.GetDatabaseAsync()).KeyDeleteAsync([.. keys.Select(k => (RedisKey)k)]);
            Recovered();
        }
        catch (Exception ex)
        {
            // The caller has already written the row this key stood for, so the cache now holds a stale value until its
            // TTL runs out. That is a correctness-visible event, not just slower reads: always report it.
            log.LogWarning(ex, "cache delete of {Keys} failed; those keys stay stale until they expire", string.Join(", ", keys));
            Interlocked.Exchange(ref _degraded, 1);
        }
    }

    private void Degraded(string operation, Exception ex)
    {
        if (Interlocked.Exchange(ref _degraded, 1) == 0)
            log.LogWarning("cache {Operation} failed ({Message}); serving from the database until Redis is back", operation, ex.Message);
        else
            log.LogDebug("cache {Operation} skipped: {Message}", operation, ex.Message);
    }

    private void Recovered()
    {
        if (Interlocked.Exchange(ref _degraded, 0) == 1) log.LogInformation("cache is answering again");
    }
}
