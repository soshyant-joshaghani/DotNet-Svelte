using System.Diagnostics;

namespace DotnetSvelte.Core.Http;

/// <summary>The id of the running request. The server makes it; a caller cannot choose it.</summary>
public static class RequestId
{
    public const string Header = "X-Correlation-Id";

    private static readonly AsyncLocal<Guid?> Holder = new();

    public static Guid? Current => Holder.Value;

    internal static Guid Begin()
    {
        var id = Guid.NewGuid();
        Holder.Value = id;
        return id;
    }
}

/// <summary>
/// Gives each request an id, sends it back as <c>X-Correlation-Id</c>, puts it on every log line of the request and
/// writes one access-log line (the path without its query, which can hold secrets).
/// </summary>
public sealed class RequestIdMiddleware(RequestDelegate next, ILogger<RequestIdMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        var id = RequestId.Begin();
        ctx.Response.OnStarting(() =>
        {
            ctx.Response.Headers[RequestId.Header] = id.ToString();
            return Task.CompletedTask;
        });

        using var scope = log.BeginScope("request_id={RequestId}", id);
        var started = Stopwatch.GetTimestamp();
        await next(ctx);
        log.LogInformation("{Method} {Path} -> {Status} in {Milliseconds:0} ms",
            ctx.Request.Method, ctx.Request.Path, ctx.Response.StatusCode,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
