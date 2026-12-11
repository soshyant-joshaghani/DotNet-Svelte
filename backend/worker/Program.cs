using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Jobs;
using DotnetSvelte.Worker;

namespace DotnetSvelte.Worker;

public static class WorkerProgram
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Configuration.AddDotEnv();

        var settings = Settings.From(builder.Configuration);
        builder.Services.AddSingleton(settings);
        // Scopes carry the request id of the request that queued a job onto the job's log lines.
        builder.Logging.AddSimpleConsole(o => o.IncludeScopes = true);
        // The shared connection (the heartbeat). The job consumer opens its own, because its claim blocks.
        builder.Services.AddSingleton(new RedisConnection(settings));
        builder.Services.AddHostedService<WorkerHeartbeat>();
        builder.Services.AddSingleton<IJobTasks, JobTasks>();
        builder.Services.AddSingleton<JobProcessor>();
        builder.Services.AddHostedService<JobWorker>();

        await builder.Build().RunAsync();
    }
}
