namespace DotnetSvelte.Modules.Base.Auth;

public static class AuthResponseCodes
{
    public const string BadCredentials = "AUTH_BAD_CREDENTIALS";
    public const string InactiveUser = "AUTH_INACTIVE_USER";
    public const string TooManyAttempts = "AUTH_TOO_MANY_ATTEMPTS";
}
