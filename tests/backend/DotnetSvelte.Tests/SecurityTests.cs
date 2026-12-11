using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Security;
using Microsoft.AspNetCore.WebUtilities;

namespace DotnetSvelte.Tests;

/// <summary>The security stamp, the token's claims and key, and the password hasher.</summary>
public class SecurityTests : IClassFixture<TestApp>
{
    private const string Secret = "test-secret-key-not-for-production";
    private readonly TestApp _app;

    public SecurityTests(TestApp app) => _app = app;

    private static async Task<HttpResponseMessage> Patch(HttpClient admin, Guid id, object body) =>
        await admin.PatchAsync($"/api/v1/base/users/{id}/admin", JsonContent.Create(body, options: Json.Options));

    private static HttpRequestMessage MeWith(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/base/login/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    [Fact]
    public async Task ANewPassword_EndsTheSessionsIssuedUnderTheOldOne()
    {
        var (user, client) = await _app.NewUserClientAsync();
        var admin = await _app.AdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/base/login/me")).StatusCode);
        var before = user.SecurityStamp;

        Assert.Equal(HttpStatusCode.OK, (await Patch(admin, user.Id, new { password = "a-brand-new-password" })).StatusCode);

        Assert.NotEqual(before, user.SecurityStamp);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/base/login/me")).StatusCode);
        // Signing in again works, and the new token carries the new stamp.
        var fresh = await _app.ClientAsync(user.Email, "a-brand-new-password");
        Assert.Equal(HttpStatusCode.OK, (await fresh.GetAsync("/api/v1/base/login/me")).StatusCode);
    }

    [Fact]
    public async Task Deactivating_EndsTheOpenSessionsAtOnce()
    {
        var (user, client) = await _app.NewUserClientAsync();
        var admin = await _app.AdminClientAsync();

        await Patch(admin, user.Id, new { is_active = false });

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/base/login/me")).StatusCode);
    }

    [Fact]
    public async Task AnUnrelatedUpdate_KeepsTheSessions()
    {
        var (user, client) = await _app.NewUserClientAsync();
        var admin = await _app.AdminClientAsync();
        var before = user.SecurityStamp;

        await Patch(admin, user.Id, new { full_name = "Renamed" });

        Assert.Equal(before, user.SecurityStamp);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/base/login/me")).StatusCode);
    }

    [Fact]
    public async Task ATokenWithAnotherStamp_IsRefused()
    {
        var user = await _app.AddUserAsync($"{Guid.NewGuid():N}@example.com");
        var token = new JwtTokenService(new Settings { SecretKey = Secret })
            .Create(user.Id, "not-the-stamp", TimeSpan.FromMinutes(5));

        var response = await _app.CreateClient().SendAsync(MeWith(token));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void ATokenSignedWithTheRawSecret_IsRefused()
    {
        // What the code did before the subkey: HMAC with SECRET_KEY itself. It must not verify any more.
        var tokens = new JwtTokenService(new Settings { SecretKey = Secret });
        var good = tokens.Create(Guid.NewGuid(), "s", TimeSpan.FromMinutes(5));
        var parts = good.Split('.');
        var raw = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));

        Assert.NotNull(tokens.Validate(good));
        Assert.Null(tokens.Validate($"{parts[0]}.{parts[1]}.{Base64UrlTextEncoder.Encode(raw)}"));
    }

    [Fact]
    public void ATokenForAnotherAudience_IsRefused()
    {
        var tokens = new JwtTokenService(new Settings { SecretKey = Secret });
        var header = Base64UrlTextEncoder.Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());
        var payload = Base64UrlTextEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = Guid.NewGuid().ToString(),
            aud = "somebody-else",
            stm = "s",
            exp = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
        }));
        var signature = HMACSHA256.HashData(
            SecretKeys.For(Secret, SecretKeys.TokenSigning), Encoding.ASCII.GetBytes($"{header}.{payload}"));

        Assert.Null(tokens.Validate($"{header}.{payload}.{Base64UrlTextEncoder.Encode(signature)}"));
    }

    [Fact]
    public void ATokenWithoutAStamp_IsRefused()
    {
        var header = Base64UrlTextEncoder.Encode("""{"alg":"HS256","typ":"JWT"}"""u8.ToArray());
        var payload = Base64UrlTextEncoder.Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            sub = Guid.NewGuid().ToString(),
            aud = JwtTokenService.Audience,
            exp = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
        }));
        var signature = HMACSHA256.HashData(
            SecretKeys.For(Secret, SecretKeys.TokenSigning), Encoding.ASCII.GetBytes($"{header}.{payload}"));

        Assert.Null(new JwtTokenService(new Settings { SecretKey = Secret })
            .Validate($"{header}.{payload}.{Base64UrlTextEncoder.Encode(signature)}"));
    }

    [Fact]
    public void SecretKeys_AreDeterministicSeparatedByPurposeAndNotTheSecret()
    {
        var a = SecretKeys.For(Secret, SecretKeys.TokenSigning);

        Assert.Equal(32, a.Length);
        Assert.Equal(a, SecretKeys.For(Secret, SecretKeys.TokenSigning));
        Assert.NotEqual(a, SecretKeys.For(Secret, "another-purpose"));
        Assert.NotEqual(a, SecretKeys.For("another-secret", SecretKeys.TokenSigning));
        Assert.NotEqual(Encoding.UTF8.GetBytes(Secret)[..32], a);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Verify_ToleratesAMissingHash(string? hash) => Assert.False(PasswordHasher.Verify("whatever", hash));

    [Fact]
    public void UseTestCost_LowersTheCostOfNewHashesAndOldHashesStillVerify()
    {
        Assert.StartsWith("$2b$04$", PasswordHasher.Hash("pw"));
        Assert.Equal(4, PasswordHasher.Cost);

        const string cost12 = "$2b$12$LACsF0utmWoo5lQrqmGlJOP3BZlXDClW/EP/hHGG9/flMtj5Gnb96";
        Assert.True(PasswordHasher.Verify("Admin@1234", cost12));
    }

    [Fact]
    public async Task LoginForAnUnknownEmail_AnswersLikeAWrongPasswordAndDoesTheWorkOfACheck()
    {
        var client = _app.CreateClient();
        var form = (string user) => new FormUrlEncodedContent(
            new Dictionary<string, string> { ["username"] = user, ["password"] = "wrong-password" });

        var known = await client.PostAsync("/api/v1/base/login/access-token", form(TestApp.AdminEmail));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var unknown = await client.PostAsync("/api/v1/base/login/access-token", form("nobody@example.com"));
        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.DetailAsync(), await unknown.DetailAsync());
        // The dummy check is hashed at the production cost (about 200 to 400 ms); the real check here costs a few ms.
        Assert.True(elapsed > TimeSpan.FromMilliseconds(80), $"an unknown email answered in {elapsed.TotalMilliseconds:0} ms");
    }
}
