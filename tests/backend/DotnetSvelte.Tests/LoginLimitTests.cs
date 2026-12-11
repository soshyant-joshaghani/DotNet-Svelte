using System.Net;
using DotnetSvelte.Modules.Base.Auth;

namespace DotnetSvelte.Tests;

/// <summary>The login's rate limits, and the client address they key on.</summary>
public class LoginLimitTests
{
    private static Task<HttpResponseMessage> Login(HttpClient client, string user, string password, string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/base/login/access-token")
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string> { ["username"] = user, ["password"] = password }),
        };
        if (forwardedFor is not null) request.Headers.Add("X-Forwarded-For", forwardedFor);
        return client.SendAsync(request);
    }

    [Fact]
    public async Task AccountIsLockedAfterTooManyWrongPasswords_EvenForTheRightOne()
    {
        using var app = new TestApp();
        var client = app.CreateClient();
        var user = await app.AddUserAsync("limited@example.com");

        for (var i = 0; i < AuthService.MaxFailuresPerIdentity; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Login(client, user.Email, "wrong")).StatusCode);

        var blocked = await Login(client, user.Email, "password123");
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        var body = await blocked.BodyAsync();
        Assert.Equal(AuthResponseCodes.TooManyAttempts, body.GetProperty("code").GetString());
        Assert.Equal(429, body.GetProperty("meta").GetProperty("status").GetInt32());

        // Another account is not affected.
        var other = await app.AddUserAsync("other@example.com");
        Assert.Equal(HttpStatusCode.OK, (await Login(client, other.Email, "password123")).StatusCode);
    }

    [Fact]
    public async Task TheLimitIsPerEmailWhateverItsCase()
    {
        using var app = new TestApp();
        var client = app.CreateClient();
        await app.AddUserAsync("case@example.com");

        for (var i = 0; i < AuthService.MaxFailuresPerIdentity; i++)
            await Login(client, i % 2 == 0 ? "case@example.com" : " CASE@example.com ", "wrong");

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(client, "case@example.com", "password123")).StatusCode);
    }

    [Fact]
    public async Task SuccessfulLogins_NeverUseTheBudget()
    {
        using var app = new TestApp();
        var client = app.CreateClient();
        var user = await app.AddUserAsync("fine@example.com");

        for (var i = 0; i < AuthService.MaxFailuresPerIdentity + 5; i++)
            Assert.Equal(HttpStatusCode.OK, (await Login(client, user.Email, "password123")).StatusCode);
    }

    [Fact]
    public async Task OneAddressTryingManyAccounts_IsStopped()
    {
        using var app = new ConfiguredApp(("TRUSTED_PROXY_HOPS", "1"));
        var client = app.CreateClient();

        for (var i = 0; i < AuthService.MaxFailuresPerIp; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Login(client, $"nobody{i}@example.com", "wrong", "203.0.113.9")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Login(client, "nobody-else@example.com", "wrong", "203.0.113.9")).StatusCode);
        // A different caller address starts with a clean count.
        Assert.Equal(HttpStatusCode.BadRequest, (await Login(client, "nobody-else@example.com", "wrong", "203.0.113.10")).StatusCode);
    }

    [Fact]
    public async Task OnlyTheEntryTheProxyAppended_IsTheClientAddress()
    {
        using var app = new ConfiguredApp(("TRUSTED_PROXY_HOPS", "1"));

        // "1.1.1.1" is what the caller claimed; "2.2.2.2" is what our one proxy saw and appended.
        await Login(app.CreateClient(), "x@example.com", "wrong", "1.1.1.1, 2.2.2.2");

        Assert.Equal(1, await app.Limiter.CountAsync("login:ip:2.2.2.2"));
        Assert.Equal(0, await app.Limiter.CountAsync("login:ip:1.1.1.1"));
    }

    [Fact]
    public async Task WithNoTrustedProxy_TheHeaderIsIgnored()
    {
        using var app = new ConfiguredApp(("TRUSTED_PROXY_HOPS", "0"));

        await Login(app.CreateClient(), "x@example.com", "wrong", "2.2.2.2");

        Assert.Equal(0, await app.Limiter.CountAsync("login:ip:2.2.2.2"));
    }

    [Fact]
    public async Task WhenTheLimiterIsDown_LoginFailsOpen()
    {
        using var app = new TestApp();
        app.Limiter.Unavailable = true;
        var client = app.CreateClient();
        var user = await app.AddUserAsync("open@example.com");

        for (var i = 0; i < AuthService.MaxFailuresPerIdentity + 3; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await Login(client, user.Email, "wrong")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Login(client, user.Email, "password123")).StatusCode);
    }
}
