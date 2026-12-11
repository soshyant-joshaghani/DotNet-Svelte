using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.Health;
using DotnetSvelte.Core.Jobs;
using DotnetSvelte.Core.OpenApi;
using DotnetSvelte.Modules.Base;
using DotnetSvelte.Modules.Base.Users;

namespace DotnetSvelte.Modules.Sys;

public sealed record PrivateUserCreate
{
    public required string Email { get; init; }
    public required string Password { get; init; }
    public string? FullName { get; init; }
}

public sealed record JobEnqueued(string JobId, string Message);

/// <summary>What <c>/utils/ready</c> says: the overall status and one status per dependency (ok, degraded or down).</summary>
public sealed record ReadyReport(string Status, IReadOnlyDictionary<string, string> Checks);

public static class SystemRouter
{
    public static void MapSystem(this IEndpointRouteBuilder api)
    {
        api.MapGet("/utils/health-check", () => true)
            .WithTags("[SYSTEM] System - Utils")
            .WithName("utils_health_check");

        // Liveness answers true while the process runs (CONTRACT.md). Readiness is the deeper question a load balancer
        // or an operator asks: can this instance do its job? Postgres decides (503 when it is down); Redis and the
        // worker are reported but only degrade the answer. Public, so the body says statuses and nothing else; the
        // reason of a failing probe goes to the log.
        api.MapGet("/utils/ready", async (HealthService health, ILogger<HealthService> log, CancellationToken ct) =>
            {
                var report = await health.CheckAsync(ct);
                foreach (var (name, result) in report.Checks.Where(c => c.Value.Status != HealthStatus.Ok))
                    log.LogWarning("health probe {Probe} is {ProbeStatus}: {Detail}", name, result.Status, result.Detail ?? "no detail given");

                var checks = report.Checks.ToDictionary(c => c.Key, c => c.Value.Status);
                if (report.Status == HealthStatus.Down)
                    throw AppException.Unavailable("Not ready", SystemResponseCodes.NotReady,
                        details: checks.ToDictionary(c => c.Key, c => (object?)c.Value));
                return new ReadyReport(report.Status, checks);
            })
            .WithTags("[SYSTEM] System - Utils")
            .WithName("utils_ready")
            .WithErrors(new ApiErrorDoc(SystemResponseCodes.NotReady, 503, "The database is unreachable; meta.details lists each check"));
    }

    /// <summary>Local-development helpers; only mapped when ENVIRONMENT=local.</summary>
    public static void MapPrivate(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/private").WithTags("[SYSTEM] System - Private");

        group.MapGet("/ping", () => new MessageResponse("private ok"))
            .WithName("private_ping");

        group.MapPost("/users", (PrivateUserCreate body, UserService users) =>
                users.CreateAsync(new UserCreate { Email = body.Email, Password = body.Password, FullName = body.FullName }))
            .WithName("private_create_user");

        group.MapPost("/jobs/ping", async (IJobQueue jobs, string message = "ping") =>
            {
                var id = await jobs.EnqueueAsync("ping", new { message });
                return new JobEnqueued(id, message);
            })
            .WithName("private_enqueue_ping_job");
    }
}
