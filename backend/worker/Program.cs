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
        builder.Services.AddSingleton(new RedisConnection(settings, commandTimeoutMs: 10_000));
        builder.Services.AddSingleton<IJobTasks, JobTasks>();
        builder.Services.AddSingleton<JobProcessor>();
        builder.Services.AddHostedService<JobWorker>();

        await builder.Build().RunAsync();
    }
}
