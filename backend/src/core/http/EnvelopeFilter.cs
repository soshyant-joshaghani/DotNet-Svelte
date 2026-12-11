using DotnetSvelte.Core.Config;

namespace DotnetSvelte.Core.Http;

/// <summary>Endpoint metadata: an outside standard fixes this body, so it is not enveloped.</summary>
public sealed record BareResponse(string? Reason = null);

/// <summary>
/// Wraps a successful answer in the envelope. It is added once, to the API group, so an endpoint just returns its DTO.
/// A 204, a file or a redirect passes through.
/// </summary>
public sealed class EnvelopeFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var result = await next(context);
        if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<BareResponse>() is not null) return result;

        return result switch
        {
            // Results.Json(dto, statusCode: 201) keeps its status.
            IValueHttpResult json => Wrap(json.Value, (result as IStatusCodeHttpResult)?.StatusCode ?? 200),
            IResult => result,
            _ => Wrap(result, 200),
        };
    }

    private static IResult Wrap(object? data, int status) =>
        Results.Json(ApiEnvelope.Success(data, status), Json.Options, statusCode: status);
}

public static class EnvelopeExtensions
{
    /// <param name="builder">The endpoint.</param>
    /// <param name="reason">Why it answers outside the envelope; it reaches the specification and the generated docs.</param>
    public static TBuilder ExcludeFromEnvelope<TBuilder>(this TBuilder builder, string? reason = null)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new BareResponse(reason));
}
