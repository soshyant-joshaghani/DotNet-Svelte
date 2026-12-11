using System.Text.Json;
using DotnetSvelte.Core.Config;

namespace DotnetSvelte.Core.Jobs;

/// <summary>The tasks a worker can run, by name. Each must be safe to run twice.</summary>
public interface IJobTasks
{
    bool TryGet(string name, out Func<JsonElement, Task> task);
}

/// <summary>What becomes of a claimed job.</summary>
public abstract record JobOutcome
{
    public sealed record Done : JobOutcome;

    /// <summary>Claimed before its retry time, so it goes back as it is.</summary>
    public sealed record NotDue : JobOutcome;

    public sealed record Retry(JobMessage Job) : JobOutcome;

    /// <summary>Given up; <paramref name="Payload"/> is what the dead list keeps.</summary>
    public sealed record Dead(string Payload) : JobOutcome;
}

/// <summary>Runs one job and decides what happens to it next. The worker does the Redis side.</summary>
public sealed class JobProcessor(IJobTasks tasks, ILogger<JobProcessor> log)
{
    public async Task<JobOutcome> ProcessAsync(string payload)
    {
        if (Parse(payload) is not { } job)
        {
            log.LogError("unreadable job moved to {Dead}", JobProtocol.DeadKey);
            return new JobOutcome.Dead(payload);
        }
        if (job.NotBefore > DateTime.UtcNow) return new JobOutcome.NotDue();

        // Everything the task logs carries the id of the request that queued it, and the job's own id.
        using var scope = log.BeginScope("request_id={RequestId} job_id={JobId}", job.RequestId?.ToString() ?? "-", job.Id);
        if (!tasks.TryGet(job.Task, out var run))
        {
            log.LogError("job {Id} has unknown task {Task}; moved to {Dead}", job.Id, job.Task, JobProtocol.DeadKey);
            return new JobOutcome.Dead(payload);
        }

        try
        {
            await run(job.Args);
            return new JobOutcome.Done();
        }
        catch (Exception ex)
        {
            return AfterFailure(job, ex);
        }
    }

    private JobOutcome AfterFailure(JobMessage job, Exception ex)
    {
        var attempt = (job.Attempt ?? 0) + 1;
        var failed = job with { Attempt = attempt, LastError = ex.Message };
        if (attempt > JobProtocol.MaxRetries)
        {
            log.LogError(ex, "job {Id} ({Task}) failed {Attempts} times; moved to {Dead}",
                job.Id, job.Task, attempt, JobProtocol.DeadKey);
            return new JobOutcome.Dead(JsonSerializer.Serialize(failed, Json.Options));
        }

        var wait = TimeSpan.FromSeconds(Math.Pow(5, attempt));
        log.LogWarning("job {Id} ({Task}) failed: {Message}; retry {Attempt}/{Max} in {Seconds} s",
            job.Id, job.Task, ex.Message, attempt, JobProtocol.MaxRetries, wait.TotalSeconds);
        return new JobOutcome.Retry(failed with { NotBefore = DateTime.UtcNow + wait });
    }

    private static JobMessage? Parse(string payload)
    {
        try
        {
            var job = JsonSerializer.Deserialize<JobMessage>(payload, Json.Options);
            return job is { Id: not null, Task: not null, Args.ValueKind: JsonValueKind.Object } ? job : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
