using System.Text.Json;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace DotnetSvelte.Core.Errors;

/// <summary>The only place a failure becomes a response body, whatever raised it.</summary>
public sealed class ErrorHandlingMiddleware(
    RequestDelegate next,
    Settings settings,
    ILogger<ErrorHandlingMiddleware> log)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (Exception ex) when (!ctx.Response.HasStarted)
        {
            ctx.Response.Clear();
            await Write(ctx, ex switch
            {
                AppException app => app,
                // The parser's own text is not passed on: it describes our internals.
                BadHttpRequestException { StatusCode: 400 } or JsonException => AppException.Invalid("Invalid request"),
                BadHttpRequestException bad => Refused(bad.StatusCode),
                _ => Unexpected(ex),
            });
            return;
        }

        // Routing refuses a request (404, 405, 415) without writing a body.
        if (ctx.Response is { HasStarted: false, StatusCode: >= 400, ContentLength: null, ContentType: null })
            await Write(ctx, Refused(ctx.Response.StatusCode));
    }

    private static AppException Refused(int status) => new(status, ReasonPhrases.GetReasonPhrase(status));

    private AppException Unexpected(Exception ex)
    {
        log.LogError(ex, "Unhandled exception");
        return new AppException(500, settings.IsLocal ? ex.Message : "Internal Server Error");
    }

    private static Task Write(HttpContext ctx, AppException error)
    {
        if (error.BearerChallenge) ctx.Response.Headers.WWWAuthenticate = "Bearer";
        ctx.Response.StatusCode = error.StatusCode;
        return ctx.Response.WriteAsJsonAsync(ApiEnvelope.Failure(error), Json.Options);
    }
}
