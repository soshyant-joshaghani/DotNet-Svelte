using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace DotnetSvelte.Tests;

public class EnvelopeTests(TestApp app) : IClassFixture<TestApp>
{
    private const string Notes = "/api/v1/sample/notes";

    [Fact]
    public async Task Success_WrapsThePayload_AndNamesTheRequest()
    {
        var response = await app.CreateClient().GetAsync("/api/v1/utils/health-check");

        var body = await response.BodyAsync();
        Assert.Equal("SUCCESS", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("data").GetBoolean());
        var meta = body.GetProperty("meta");
        Assert.Equal(200, meta.GetProperty("status").GetInt32());
        Assert.Equal(RequestIdOf(response), meta.GetProperty("request_id").GetString());
        Assert.True(meta.GetProperty("timestamp").GetDateTime() > DateTime.UtcNow.AddMinutes(-1));
        Assert.False(meta.TryGetProperty("message", out _));
    }

    [Fact]
    public async Task Created_KeepsItsStatus()
    {
        var (_, client) = await app.NewUserClientAsync();

        var response = await client.PostAsJsonAsync(Notes, new { title = "x" });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(201, (await response.BodyAsync()).GetProperty("meta").GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task NoContent_HasNoBody()
    {
        var (_, client) = await app.NewUserClientAsync();
        var note = await (await client.PostAsJsonAsync(Notes, new { title = "x" })).JsonAsync();

        var response = await client.DeleteAsync($"{Notes}/{note.GetProperty("id").GetString()}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Token_IsBare()
    {
        var body = await (await LoginAsync(TestApp.AdminEmail, TestApp.AdminPassword)).BodyAsync();

        Assert.True(body.TryGetProperty("access_token", out _));
        Assert.False(body.TryGetProperty("code", out _));
    }

    [Theory]
    [InlineData("GET", "/api/v1/nope", 404, "NOT_FOUND")]
    [InlineData("PUT", "/api/v1/utils/health-check", 405, "METHOD_NOT_ALLOWED")]
    [InlineData("GET", "/api/v1/base/login/me", 401, "UNAUTHORIZED")]
    public async Task Failures_HaveTheSameShape(string method, string path, int status, string code)
    {
        var response = await app.CreateClient().SendAsync(new HttpRequestMessage(new HttpMethod(method), path));

        await AssertFailureAsync(response, status, code);
    }

    [Fact]
    public async Task ValidationFailure_NamesTheField()
    {
        var (_, client) = await app.NewUserClientAsync();

        var response = await client.PostAsJsonAsync(Notes, new { title = "   " });

        var meta = await AssertFailureAsync(response, 422, "VALIDATION_FAILED");
        Assert.Equal("title", meta.GetProperty("field").GetString());
    }

    [Fact]
    public async Task MalformedBody_Is422_WithoutTheParsersText()
    {
        var (_, client) = await app.NewUserClientAsync();

        var response = await client.PostAsync(Notes, new StringContent("{", Encoding.UTF8, "application/json"));

        var meta = await AssertFailureAsync(response, 422, "VALIDATION_FAILED");
        Assert.Equal("Invalid request", meta.GetProperty("message").GetString());
    }

    [Fact]
    public async Task BusinessCodes_TellFailuresApart()
    {
        var admin = await app.AdminClientAsync();
        var inactive = await app.AddUserAsync($"{Guid.NewGuid():N}@example.com", active: false);

        await AssertFailureAsync(await LoginAsync(TestApp.AdminEmail, "wrong-password"), 400, "AUTH_BAD_CREDENTIALS");
        await AssertFailureAsync(await LoginAsync(inactive.Email, "password123"), 400, "AUTH_INACTIVE_USER");
        await AssertFailureAsync(
            await admin.PostAsJsonAsync("/api/v1/base/users/admin",
                new { email = TestApp.AdminEmail, password = "password123" }),
            400, "USER_EMAIL_TAKEN");
    }

    [Fact]
    public async Task Cors_ExposesTheRequestId()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/utils/health-check");
        request.Headers.Add("Origin", "http://dashboard.localhost");

        var response = await app.CreateClient().SendAsync(request);

        Assert.Contains("X-Correlation-Id", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
    }

    [Fact]
    public async Task Specification_DescribesTheEnvelope()
    {
        var spec = await (await app.CreateClient().GetAsync("/api/v1/openapi.json")).BodyAsync();

        JsonElement SchemaOf(string path, string method) => spec.GetProperty("paths").GetProperty(path)
            .GetProperty(method).GetProperty("responses").GetProperty("200").GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");

        var list = SchemaOf(Notes, "get").GetProperty("properties");
        Assert.True(list.TryGetProperty("data", out _));
        Assert.True(list.TryGetProperty("meta", out _));
        Assert.True(spec.GetProperty("components").GetProperty("schemas").GetProperty("ResponseMeta")
            .GetProperty("properties").TryGetProperty("request_id", out _));
        Assert.DoesNotContain("\"meta\"", SchemaOf("/api/v1/base/login/access-token", "post").GetRawText());
    }

    [Fact]
    public async Task Specification_DeclaresTheBusinessErrorsOfARoute_AndTheCodeCatalogue()
    {
        var spec = await (await app.CreateClient().GetAsync("/api/v1/openapi.json")).BodyAsync();

        var login = spec.GetProperty("paths").GetProperty("/api/v1/base/login/access-token").GetProperty("post");
        var declared = login.GetProperty("x-error-codes").EnumerateArray()
            .Select(e => (e.GetProperty("code").GetString(), e.GetProperty("status").GetInt32())).ToList();
        Assert.Contains(("AUTH_TOO_MANY_ATTEMPTS", 429), declared);
        Assert.Contains("AUTH_TOO_MANY_ATTEMPTS", login.GetProperty("responses").GetProperty("429")
            .GetProperty("description").GetString());
        Assert.True(login.TryGetProperty("x-raw-response", out _));

        var codes = spec.GetProperty("x-response-codes").EnumerateArray().Select(c => c.GetString()).ToList();
        Assert.Contains("SYSTEM_NOT_READY", codes);
        Assert.Contains("TOO_MANY_REQUESTS", codes);
        Assert.Contains("USER_EMAIL_TAKEN", codes);
    }

    [Theory]
    [InlineData("--openapi", "out.json", true, "out.json")]
    [InlineData("--openapi", null, true, "openapi.json")]
    [InlineData("--other", null, false, "")]
    public void TheDumpCommand_IsRequestedByTheFlag(string flag, string? path, bool requested, string expected)
    {
        string[] args = path is null ? [flag] : [flag, path];

        Assert.Equal(requested, DotnetSvelte.Core.OpenApi.OpenApiDumpCommand.IsRequested(args, out var found));
        Assert.Equal(expected, found);
    }

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        app.CreateClient().PostAsync("/api/v1/base/login/access-token", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["username"] = email, ["password"] = password }));

    private static string RequestIdOf(HttpResponseMessage response) =>
        response.Headers.GetValues("X-Correlation-Id").Single();

    private static async Task<JsonElement> AssertFailureAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        var body = await response.BodyAsync();
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("data").ValueKind);
        var meta = body.GetProperty("meta");
        Assert.Equal(status, meta.GetProperty("status").GetInt32());
        Assert.NotEmpty(meta.GetProperty("message").GetString()!);
        Assert.Equal(RequestIdOf(response), meta.GetProperty("request_id").GetString());
        return meta;
    }
}
