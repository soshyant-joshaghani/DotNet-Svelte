namespace DotnetSvelte.Core.Errors;

/// <summary>
/// Every deliberate failure. <c>ErrorHandlingMiddleware</c> writes it as the error envelope: pass <c>code</c> when a
/// client has to tell this failure from others with the same status, and <c>field</c> when one input is at fault.
/// </summary>
public sealed class AppException(
    int statusCode,
    string detail,
    string? code = null,
    string? field = null,
    IReadOnlyDictionary<string, object?>? details = null,
    bool bearerChallenge = false) : Exception(detail)
{
    public int StatusCode { get; } = statusCode;
    public string Detail { get; } = detail;
    public string Code { get; } = code ?? ResponseCodes.FromStatus(statusCode);
    public string? Field { get; } = field;
    public IReadOnlyDictionary<string, object?>? Details { get; } = details;
    public bool BearerChallenge { get; } = bearerChallenge;

    public static AppException BadRequest(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(400, detail, code, field, details);

    public static AppException NotAuthenticated() => new(401, "Not authenticated", bearerChallenge: true);

    public static AppException InvalidCredentials() => new(401, "Could not validate credentials", bearerChallenge: true);

    public static AppException Forbidden(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(403, detail, code, field, details);

    public static AppException NotFound(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(404, detail, code, field, details);

    public static AppException Conflict(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(409, detail, code, field, details);

    public static AppException Invalid(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(422, detail, code, field, details);

    public static AppException TooManyRequests(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(429, detail, code, field, details);

    public static AppException Unavailable(string detail, string? code = null, string? field = null,
        IReadOnlyDictionary<string, object?>? details = null) => new(503, detail, code, field, details);
}
