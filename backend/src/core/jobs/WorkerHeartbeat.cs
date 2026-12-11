using DotnetSvelte.Core.Cache;

namespace DotnetSvelte.Core.Jobs;

/// <summary>Where the worker says it is alive and where <c>/utils/ready</c> looks for it.</summary>
public static class HeartbeatKeys
{
    public const string Worker = "foxg:worker:heartbeat";
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan Ttl = TimeSpan.FromSeconds(35);
}

/// <summary>The worker's heartbeat: a short-lived Redis key refreshed every few seconds.</summary>
public sealed class WorkerHeartbeat(RedisConnection redis, ILogger<WorkerHeartbeat> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var db = await redis.GetDatabaseAsync();
                await db.StringSetAsync(HeartbeatKeys.Worker, DateTime.UtcNow.ToString("O"), HeartbeatKeys.Ttl);
            }
            catch (Exception ex)
            {
                log.LogWarning("worker heartbeat failed: {Message}", ex.Message);
            }

            try
            {
                await Task.Delay(HeartbeatKeys.Beat, stop);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
