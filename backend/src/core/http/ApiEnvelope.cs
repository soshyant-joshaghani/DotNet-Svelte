using System.Text.Json.Serialization;
using DotnetSvelte.Core.Errors;

namespace DotnetSvelte.Core.Http;

/// <summary>
/// The shape of every JSON answer under <c>/api/v1</c> (docs/frontend/api-contract.md). Handlers never build it:
/// <see cref="EnvelopeFilter"/> wraps what they return, and <c>ErrorHandlingMiddleware</c> writes failures.
/// </summary>
public sealed record ApiEnvelope(string Code, object? Data, ResponseMeta Meta)
{
    public static ApiEnvelope Success(object? data, int status) =>
        new(ResponseCodes.Success, data, ResponseMeta.For(status));

    public static ApiEnvelope Failure(AppException error) => new(error.Code, null, ResponseMeta.For(error.StatusCode) with
    {
        Message = error.Detail,
        Field = error.Field,
        Details = error.Details,
    });
}

/// <summary>Facts about the answer. The last three are only there on a failure that has them.</summary>
public sealed record ResponseMeta(Guid? RequestId, DateTime Timestamp, int Status)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Field { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, object?>? Details { get; init; }

    public static ResponseMeta For(int status) => new(Http.RequestId.Current, DateTime.UtcNow, status);
}
