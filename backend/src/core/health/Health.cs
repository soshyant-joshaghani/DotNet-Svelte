using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Db;
using DotnetSvelte.Core.Jobs;
using Microsoft.EntityFrameworkCore;

namespace DotnetSvelte.Core.Health;

public static class HealthStatus
{
    public const string Ok = "ok";

    /// <summary>Something non-critical is missing (Redis, the worker); the API still serves.</summary>
    public const string Degraded = "degraded";

    public const string Down = "down";
}

public sealed record ProbeResult(string Status, string? Detail = null);

public interface IHealthProbe
{
    string Name { get; }

    /// <summary>A critical probe that fails makes the whole service <c>down</c> (HTTP 503); otherwise it is only <c>degraded</c>.</summary>
    bool Critical { get; }

    Task<ProbeResult> CheckAsync(CancellationToken ct);
}

public sealed record HealthReport(string Status, IReadOnlyDictionary<string, ProbeResult> Checks);

/// <summary>Combines the probes: any failed critical probe is <c>down</c>, any other failure is <c>degraded</c>.</summary>
public sealed class HealthService(IEnumerable<IHealthProbe> probes)
{
    public async Task<HealthReport> CheckAsync(CancellationToken ct)
    {
        var checks = new Dictionary<string, ProbeResult>();
        var status = HealthStatus.Ok;

        foreach (var probe in probes)
        {
            ProbeResult result;
            try
            {
                result = await probe.CheckAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result = new ProbeResult(HealthStatus.Down, ex.GetType().Name);
            }

            checks[probe.Name] = result;
            if (result.Status == HealthStatus.Ok) continue;
            if (probe.Critical) status = HealthStatus.Down;
            else if (status == HealthStatus.Ok) status = HealthStatus.Degraded;
        }

        return new HealthReport(status, checks);
    }
}

public sealed class DatabaseProbe(AppDbContext db) : IHealthProbe
{
    public string Name => "database";
    public bool Critical => true;

    public async Task<ProbeResult> CheckAsync(CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct)
            ? new ProbeResult(HealthStatus.Ok)
            : new ProbeResult(HealthStatus.Down, "cannot connect");
}

public sealed class RedisProbe(RedisConnection redis) : IHealthProbe
{
    public string Name => "redis";
    public bool Critical => false;

    public async Task<ProbeResult> CheckAsync(CancellationToken ct)
    {
        var db = await redis.GetDatabaseAsync();
        await db.PingAsync();
        return new ProbeResult(HealthStatus.Ok);
    }
}

/// <summary>The worker is alive while its heartbeat key exists. A missing worker (slim profile) is only <c>degraded</c>.</summary>
public sealed class WorkerProbe(RedisConnection redis) : IHealthProbe
{
    public string Name => "worker";
    public bool Critical => false;

    public async Task<ProbeResult> CheckAsync(CancellationToken ct)
    {
        var db = await redis.GetDatabaseAsync();
        var beat = await db.StringGetAsync(HeartbeatKeys.Worker);
        return beat.HasValue
            ? new ProbeResult(HealthStatus.Ok, beat.ToString())
            : new ProbeResult(HealthStatus.Degraded, "no heartbeat");
    }
}
