using System.Text.Json;
using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.Http;

namespace DotnetSvelte.Core.Jobs;

public sealed class RedisJobQueue(RedisConnection redis) : IJobQueue
{
    public async Task<string> EnqueueAsync(string task, object args)
    {
        var job = Build(task, args);
        try
        {
            var db = await redis.GetDatabaseAsync();
            await db.ListLeftPushAsync(JobProtocol.QueueKey, JsonSerializer.Serialize(job, Json.Options));
        }
        catch (Exception ex)
        {
            throw AppException.Unavailable($"Redis unavailable: {Summary(ex)}");
        }
        return job.Id;
    }

    /// <summary>The message for a task, stamped with the id of the request that is queueing it (none outside a request).</summary>
    internal static JobMessage Build(string task, object args) => new(
        Guid.NewGuid().ToString(),
        task,
        JsonSerializer.SerializeToElement(args, Json.Options),
        DateTime.UtcNow)
    {
        RequestId = RequestId.Current,
    };

    private static string Summary(Exception ex) => ex.Message.Split(',', ';', (char)10)[0].Trim();
}
