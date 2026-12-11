using System.Net;
using DotnetSvelte.Core.Health;
using DotnetSvelte.Modules.Sys;

namespace DotnetSvelte.Tests;

public class HealthTests
{
    [Fact]
    public async Task HealthCheck_StaysTrueEvenWhenADependencyIsDown()
    {
        using var app = new TestApp();
        app.Database.Status = HealthStatus.Down;

        var response = await app.CreateClient().GetAsync("/api/v1/utils/health-check");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.JsonAsync()).GetBoolean());
    }

    [Fact]
    public async Task Ready_WhenEverythingAnswers_IsOkAndEnveloped()
    {
        using var app = new TestApp();

        var response = await app.CreateClient().GetAsync("/api/v1/utils/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await response.JsonAsync();
        Assert.Equal("ok", data.GetProperty("status").GetString());
        Assert.Equal("ok", data.GetProperty("checks").GetProperty("worker").GetString());
    }

    [Fact]
    public async Task Ready_WithoutAWorkerHeartbeat_IsDegradedButServing()
    {
        using var app = new TestApp();
        app.Worker.Status = HealthStatus.Degraded;

        var response = await app.CreateClient().GetAsync("/api/v1/utils/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var data = await response.JsonAsync();
        Assert.Equal("degraded", data.GetProperty("status").GetString());
        Assert.Equal("degraded", data.GetProperty("checks").GetProperty("worker").GetString());
    }

    [Fact]
    public async Task Ready_WhenRedisFails_IsDegraded()
    {
        using var app = new TestApp();
        app.Redis.Throws = true;

        var data = await (await app.CreateClient().GetAsync("/api/v1/utils/ready")).JsonAsync();

        Assert.Equal("degraded", data.GetProperty("status").GetString());
        Assert.Equal("down", data.GetProperty("checks").GetProperty("redis").GetString());
    }

    [Fact]
    public async Task Ready_WhenThePostgresProbeFails_Is503WithTheErrorEnvelope()
    {
        using var app = new TestApp();
        app.Database.Status = HealthStatus.Down;

        var response = await app.CreateClient().GetAsync("/api/v1/utils/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.BodyAsync();
        Assert.Equal(SystemResponseCodes.NotReady, body.GetProperty("code").GetString());
        Assert.Equal("down", body.GetProperty("meta").GetProperty("details").GetProperty("database").GetString());
        // The probe's own detail is for the log, not for a public body.
        Assert.DoesNotContain(":\"detail\"", body.GetRawText());
    }

    [Fact]
    public async Task ACriticalProbeThatThrows_IsDown()
    {
        var critical = new FakeProbe("database", critical: true) { Throws = true };

        var report = await new HealthService([critical, new FakeProbe("worker", critical: false)]).CheckAsync(default);

        Assert.Equal(HealthStatus.Down, report.Status);
        Assert.Equal(HealthStatus.Down, report.Checks["database"].Status);
    }
}
