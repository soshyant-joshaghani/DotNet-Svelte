using System.Security.Cryptography;
using System.Text;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Errors;
using DotnetSvelte.Core.RateLimit;
using DotnetSvelte.Core.Security;
using DotnetSvelte.Modules.Base.Users;

namespace DotnetSvelte.Modules.Base.Auth;

public sealed class AuthService(IUserRepository users, JwtTokenService tokens, Settings settings, IRateLimiter limiter)
{
    /// <summary>Wrong passwords one account may take inside <see cref="Window"/> before login answers 429.</summary>
    public const int MaxFailuresPerIdentity = 10;

    /// <summary>Wrong passwords one address may take inside <see cref="Window"/>, across every account it tries.</summary>
    public const int MaxFailuresPerIp = 30;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Checks the limits first and counts only a wrong password afterwards, so a success never uses the budget. When
    /// Redis is down the limiter says "unknown" and the login goes through: an outage must not lock everyone out.
    /// </summary>
    public async Task<Token> LoginAsync(string email, string password, string? clientIp)
    {
        var identityKey = IdentityKey(email);
        var ipKey = clientIp is null ? null : $"login:ip:{clientIp}";

        if (await Exhausted(identityKey, MaxFailuresPerIdentity) || (ipKey is not null && await Exhausted(ipKey, MaxFailuresPerIp)))
            throw AppException.TooManyRequests(
                "Too many failed sign-in attempts. Try again later.", AuthResponseCodes.TooManyAttempts);

        var user = await users.GetByEmailAsync(email);
        if (user is null)
            PasswordHasher.VerifyDummy(password); // the same work as a real check, so timing does not reveal accounts

        if (user is null || !PasswordHasher.Verify(password, user.HashedPassword))
        {
            await limiter.HitAsync(identityKey, Window);
            if (ipKey is not null) await limiter.HitAsync(ipKey, Window);
            throw AppException.BadRequest("Incorrect email or password", AuthResponseCodes.BadCredentials);
        }

        if (!user.IsActive) throw AppException.BadRequest("Inactive user", AuthResponseCodes.InactiveUser);

        return new Token(tokens.Create(user.Id, user.SecurityStamp, TimeSpan.FromMinutes(settings.AccessTokenExpireMinutes)));
    }

    public async Task<User> AuthenticateAsync(string? authorization)
    {
        const string scheme = "Bearer ";
        if (authorization is null || !authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            throw AppException.NotAuthenticated();

        var claims = tokens.Validate(authorization[scheme.Length..].Trim()) ?? throw AppException.InvalidCredentials();
        var user = await users.GetByIdAsync(claims.UserId) ?? throw AppException.InvalidCredentials();
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(claims.Stamp), Encoding.UTF8.GetBytes(user.SecurityStamp)))
            throw AppException.InvalidCredentials();
        return user;
    }

    private async Task<bool> Exhausted(string key, int max) => await limiter.CountAsync(key) >= max;

    /// <summary>Hashed, so a caller-chosen address of any length cannot make an oversized key.</summary>
    private static string IdentityKey(string email) =>
        "login:id:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant())));
}
