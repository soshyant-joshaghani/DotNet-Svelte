using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.Http;
using DotnetSvelte.Core.OpenApi;
using DotnetSvelte.Modules.Base.Users;

namespace DotnetSvelte.Modules.Base.Auth;

public static class AuthRouter
{
    public static void MapAuth(this IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/base/login").WithTags("[BASE] Auth");

        group.MapPost("/access-token", async (HttpContext http, AuthService auth) =>
            {
                if (!http.Request.HasFormContentType)
                    throw AppException.Invalid("username and password are required as form fields");

                var form = await http.Request.ReadFormAsync();
                if (!form.TryGetValue("username", out var username) || !form.TryGetValue("password", out var password))
                    throw AppException.Invalid("username and password are required");

                return await auth.LoginAsync(username.ToString(), password.ToString(), http.ClientIp());
            })
            .Accepts<LoginForm>("application/x-www-form-urlencoded")
            .ExcludeFromEnvelope("RFC 6749 fixes the token response, and Swagger's Authorize button reads it")
            .WithErrors(
                new ApiErrorDoc(AuthResponseCodes.BadCredentials, 400, "Unknown email or wrong password"),
                new ApiErrorDoc(AuthResponseCodes.InactiveUser, 400, "The account is deactivated"),
                new ApiErrorDoc(AuthResponseCodes.TooManyAttempts, 429, "Too many wrong passwords for this email or from this address; wait and retry"))
            .WithName("auth_login_access_token");

        group.MapGet("/me", (HttpContext http) => UserPublic.From(http.CurrentUser()))
            .RequireUser()
            .WithName("auth_login_me");
    }
}
