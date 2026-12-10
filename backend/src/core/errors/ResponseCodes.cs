namespace DotnetSvelte.Core.Errors;

/// <summary>
/// The shared values of the envelope's <c>code</c>, which clients branch on. A module's own codes live beside it, in
/// a <c>*ResponseCodes</c> class, and are listed in CONTRACT.md.
/// </summary>
public static class ResponseCodes
{
    public const string Success = "SUCCESS";

    /// <summary>The code of a failure that has none of its own.</summary>
    public static string FromStatus(int status) => status switch
    {
        400 => "BAD_REQUEST",
        401 => "UNAUTHORIZED",
        403 => "FORBIDDEN",
        404 => "NOT_FOUND",
        405 => "METHOD_NOT_ALLOWED",
        409 => "CONFLICT",
        413 => "PAYLOAD_TOO_LARGE",
        415 => "UNSUPPORTED_MEDIA_TYPE",
        422 => "VALIDATION_FAILED",
        429 => "TOO_MANY_REQUESTS",
        503 => "SERVICE_UNAVAILABLE",
        >= 500 => "INTERNAL_SERVER_ERROR",
        _ => "BAD_REQUEST",
    };
}
