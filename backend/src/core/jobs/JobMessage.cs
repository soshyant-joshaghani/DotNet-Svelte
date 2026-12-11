using System.Text.Json;
using System.Text.Json.Serialization;

namespace DotnetSvelte.Core.Jobs;

/// <summary>
/// The queue as Redis lists, shared by every FoxG backend (CONTRACT.md). Claiming a job moves it to the working list,
/// and it leaves that list only once it is done, re-queued or dead, so a worker that dies loses nothing.
/// </summary>
public static class JobProtocol
{
    public const string QueueKey = "foxg:jobs";
    public const string WorkingKey = "foxg:jobs:working";
    public const string DeadKey = "foxg:jobs:dead";
    public const int MaxRetries = 3;
    /// <summary>The newest this many dead jobs are kept.</summary>
    public const int DeadKeep = 200;
    public const int ClaimTimeoutSeconds = 5;
}

public sealed record JobMessage(string Id, string Task, JsonElement Args, DateTime EnqueuedAt)
{
    /// <summary>
    /// The id of the request that enqueued the job (its <c>X-Correlation-Id</c>), so the worker's log lines for the job
    /// can be joined to the request's. Optional: a job queued by another FoxG backend, or outside a request, has none.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? RequestId { get; init; }

    /// <summary>How many times the job has failed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Attempt { get; init; }

    /// <summary>A retry does not run before this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? NotBefore { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LastError { get; init; }
}
