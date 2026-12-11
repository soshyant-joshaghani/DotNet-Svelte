using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DotnetSvelte.Core.Errors;

namespace DotnetSvelte.Tests;

public class ErrorTests
{
    private static readonly Dictionary<string, object?> Facts = new() { ["retry_after"] = 30 };

    public static TheoryData<AppException, int, string> Shapes => new()
    {
        { AppException.BadRequest("a", "C_BAD", "f", Facts), 400, "C_BAD" },
        { AppException.Forbidden("a", "C_NO", "f", Facts), 403, "C_NO" },
        { AppException.NotFound("a", "C_GONE", "f", Facts), 404, "C_GONE" },
        { AppException.Conflict("a", "C_DUP", "f", Facts), 409, "C_DUP" },
        { AppException.Invalid("a", "C_INV", "f", Facts), 422, "C_INV" },
        { AppException.TooManyRequests("a", "C_SLOW", "f", Facts), 429, "C_SLOW" },
        { AppException.Unavailable("a", "C_DOWN", "f", Facts), 503, "C_DOWN" },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EveryFactoryTakesDetailCodeFieldAndDetails(AppException error, int status, string code)
    {
        Assert.Equal(status, error.StatusCode);
        Assert.Equal(code, error.Code);
        Assert.Equal("a", error.Detail);
        Assert.Equal("f", error.Field);
        Assert.Equal(30, error.Details!["retry_after"]);
    }

    [Theory]
    [InlineData(400, "BAD_REQUEST")]
    [InlineData(403, "FORBIDDEN")]
    [InlineData(404, "NOT_FOUND")]
    [InlineData(409, "CONFLICT")]
    [InlineData(422, "VALIDATION_FAILED")]
    [InlineData(429, "TOO_MANY_REQUESTS")]
    [InlineData(503, "SERVICE_UNAVAILABLE")]
    public void WithoutACode_TheStatusSuppliesOne(int status, string code)
    {
        var error = status switch
        {
            400 => AppException.BadRequest("x"),
            403 => AppException.Forbidden("x"),
            404 => AppException.NotFound("x"),
            409 => AppException.Conflict("x"),
            422 => AppException.Invalid("x"),
            429 => AppException.TooManyRequests("x"),
            _ => AppException.Unavailable("x"),
        };

        Assert.Equal(code, error.Code);
        Assert.Equal(code, ResponseCodes.FromStatus(status));
    }

    [Fact]
    public void Validate_PersonName_TrimsAndTreatsBlankAsNotGiven()
    {
        Assert.Null(Validate.PersonName(null));
        Assert.Null(Validate.PersonName("   "));
        Assert.Equal("Ada Lovelace", Validate.PersonName("  Ada Lovelace "));
        var tooLong = Assert.Throws<AppException>(() => Validate.PersonName(new string('x', 256)));
        Assert.Equal("full_name", tooLong.Field);
    }

    [Theory]
    [InlineData("a@b.co", true)]
    [InlineData("  a@b.co ", true)]
    [InlineData("a@b", false)]
    [InlineData("word", false)]
    [InlineData("a b@c.de", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Validate_IsEmail(string? value, bool expected) => Assert.Equal(expected, Validate.IsEmail(value));

    [Fact]
    public async Task ABlankFullName_IsStoredAsNull_AndANameIsTrimmed()
    {
        using var app = new TestApp();
        var admin = await app.AdminClientAsync();

        var created = await admin.PostAsJsonAsync("/api/v1/base/users/admin",
            new { email = "named@example.com", password = "password123", full_name = "  Ada  " });
        var user = await created.JsonAsync();
        Assert.Equal("Ada", user.GetProperty("full_name").GetString());

        var id = user.GetProperty("id").GetString();
        var cleared = await admin.PatchAsJsonAsync($"/api/v1/base/users/{id}/admin", new { full_name = "   " });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await cleared.JsonAsync()).GetProperty("full_name").ValueKind);
    }
}
