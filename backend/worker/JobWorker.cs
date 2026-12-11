using System.Text.Json;
using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Jobs;
using StackExchange.Redis;

namespace DotnetSvelte.Worker;

/// <summary>Claims one job at a time, runs it, and records what became of it.</summary>
public sealed class JobWorker : BackgroundService
{
    private static readonly TimeSpan NotDuePause = TimeSpan.FromMilliseconds(500);

    private readonly RedisConnection _redis;
    private readonly JobProcessor _processor;
    private readonly ILogger<JobWorker> _log;

    /// <summary>
    /// The consumer gets its <b>own</b> connection, not the shared one. StackExchange.Redis multiplexes every command of
    /// a connection over one socket, and a blocking claim holds that socket for its whole timeout, so sharing it would
    /// put the heartbeat behind a five-second wait. Its command timeout has to clear the claim timeout, or the client
    /// gives up before the server answers.
    /// </summary>
    public JobWorker(Settings settings, JobProcessor processor, ILogger<JobWorker> log)
    {
        _redis = new RedisConnection(settings, commandTimeoutMs: JobProtocol.ClaimTimeoutSeconds * 3 * 1000);
        _processor = processor;
        _log = log;
    }

    public override void Dispose()
    {
        _redis.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        _log.LogInformation("worker listening on {Queue}", JobProtocol.QueueKey);
        var reclaimed = false;

        while (!stop.IsCancellationRequested)
        {
            try
            {
                var db = await _redis.GetDatabaseAsync();
                if (!reclaimed)
                {
                    await ReclaimAsync(db);
                    reclaimed = true;
                }
                await ClaimAndRunAsync(db, stop);
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                _log.LogWarning("redis unavailable: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(2), stop);
            }
        }
    }

    /// <summary>A job still in the working list when a worker starts was held by one that is gone.</summary>
    private async Task ReclaimAsync(IDatabase db)
    {
        var count = 0;
        while (!(await db.ListMoveAsync(JobProtocol.WorkingKey, JobProtocol.QueueKey, ListSide.Right, ListSide.Left)).IsNull)
            count++;
        if (count > 0) _log.LogWarning("re-queued {Count} job(s) a previous worker did not finish", count);
    }

    private async Task ClaimAndRunAsync(IDatabase db, CancellationToken stop)
    {
        var claimed = await db.ExecuteAsync(
            "BLMOVE", JobProtocol.QueueKey, JobProtocol.WorkingKey, "RIGHT", "LEFT", JobProtocol.ClaimTimeoutSeconds);
        if (claimed.IsNull) return;

        var payload = (string)claimed!;
        var outcome = await _processor.ProcessAsync(payload);
        await SettleAsync(db, payload, outcome);
        if (outcome is JobOutcome.NotDue) await Task.Delay(NotDuePause, stop);
    }

    /// <summary>Moves the job on and releases the claim in one MULTI, so it is never in neither place.</summary>
    private static async Task SettleAsync(IDatabase db, string claimed, JobOutcome outcome)
    {
        var multi = db.CreateTransaction();
        switch (outcome)
        {
            case JobOutcome.NotDue:
                _ = multi.ListLeftPushAsync(JobProtocol.QueueKey, claimed);
                break;
            case JobOutcome.Retry retry:
                _ = multi.ListLeftPushAsync(JobProtocol.QueueKey, JsonSerializer.Serialize(retry.Job, Json.Options));
                break;
            case JobOutcome.Dead dead:
                _ = multi.ListLeftPushAsync(JobProtocol.DeadKey, dead.Payload);
                _ = multi.ListTrimAsync(JobProtocol.DeadKey, 0, JobProtocol.DeadKeep - 1);
                break;
        }
        _ = multi.ListRemoveAsync(JobProtocol.WorkingKey, claimed, 1);
        await multi.ExecuteAsync();
    }
}
