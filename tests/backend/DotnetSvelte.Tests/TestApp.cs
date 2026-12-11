using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DotnetSvelte.Core.Cache;
using DotnetSvelte.Core.Db;
using DotnetSvelte.Core.Health;
using DotnetSvelte.Core.Jobs;
using DotnetSvelte.Core.RateLimit;
using DotnetSvelte.Core.Security;
using DotnetSvelte.Modules.Apps.Sample;
using DotnetSvelte.Modules.Base.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace DotnetSvelte.Tests;

public sealed class FakeUserRepository : IUserRepository
{
    public List<User> Items { get; } = [];

    public Task<User?> GetByIdAsync(Guid id) => Task.FromResult(Items.FirstOrDefault(u => u.Id == id));

    public Task<User?> GetByEmailAsync(string email) => Task.FromResult(Items.FirstOrDefault(u => u.Email == email));

    public Task<(IReadOnlyList<User> Items, int Total)> ListAsync(int skip, int limit) =>
        Task.FromResult<(IReadOnlyList<User>, int)>(
            ([.. Items.OrderBy(u => u.Email, StringComparer.Ordinal).Skip(skip).Take(limit)], Items.Count));

    public Task AddAsync(User user)
    {
        Items.Add(user);
        return Task.CompletedTask;
    }

    public Task SaveAsync(User user) => Task.CompletedTask;

    public Task DeleteAsync(User user)
    {
        Items.Remove(user);
        return Task.CompletedTask;
    }
}

public sealed class FakeNoteRepository : INoteRepository
{
    public List<Note> Items { get; } = [];

    public Task<IReadOnlyList<Note>> ListByOwnerAsync(Guid ownerId) =>
        Task.FromResult<IReadOnlyList<Note>>([.. Items.Where(n => n.OwnerId == ownerId).OrderByDescending(n => n.UpdatedAt)]);

    public Task<Note?> GetByIdAsync(Guid id) => Task.FromResult(Items.FirstOrDefault(n => n.Id == id));

    public Task AddAsync(Note note)
    {
        Items.Add(note);
        return Task.CompletedTask;
    }

    public Task SaveAsync(Note note) => Task.CompletedTask;

    public Task DeleteAsync(Note note)
    {
        Items.Remove(note);
        return Task.CompletedTask;
    }

    public Task DeleteByOwnerAsync(Guid ownerId)
    {
        Items.RemoveAll(n => n.OwnerId == ownerId);
        return Task.CompletedTask;
    }
}

public sealed class FakeJobQueue : IJobQueue
{
    public List<(string Task, JsonElement Args)> Jobs { get; } = [];

    public Task<string> EnqueueAsync(string task, object args)
    {
        Jobs.Add((task, JsonSerializer.SerializeToElement(args)));
        return Task.FromResult(Guid.NewGuid().ToString());
    }
}

public sealed class FakeProbe(string name, bool critical, string status = HealthStatus.Ok) : IHealthProbe
{
    public string Name => name;
    public bool Critical => critical;
    public string Status { get; set; } = status;
    public bool Throws { get; set; }

    public Task<ProbeResult> CheckAsync(CancellationToken ct) =>
        Throws ? throw new InvalidOperationException("probe failed") : Task.FromResult(new ProbeResult(Status, "detail"));
}

public class TestApp : WebApplicationFactory<Program>
{
    static TestApp() => PasswordHasher.UseTestCost(4); // BCrypt's slowness is most of a run otherwise

    public const string AdminEmail = "admin@example.com";
    public const string AdminPassword = "Test-admin-password-1";

    public FakeUserRepository Users { get; } = new();
    public FakeNoteRepository Notes { get; } = new();
    public InMemoryCache Cache { get; } = new();
    public FakeJobQueue Jobs { get; } = new();
    public InMemoryRateLimiter Limiter { get; } = new(TimeProvider.System);
    public FakeProbe Database { get; } = new("database", critical: true);
    public FakeProbe Redis { get; } = new("redis", critical: false);
    public FakeProbe Worker { get; } = new("worker", critical: false);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ENVIRONMENT", "local");
        builder.UseSetting("SECRET_KEY", "test-secret-key-not-for-production");
        builder.UseSetting("FIRST_SUPERUSER", AdminEmail);
        builder.UseSetting("FIRST_SUPERUSER_PASSWORD", AdminPassword);

        builder.ConfigureServices(services =>
        {
            services.Remove(services.Single(d => d.ImplementationType == typeof(DbMigrationService)));
            services.RemoveAll<IUserRepository>();
            services.RemoveAll<INoteRepository>();
            services.RemoveAll<ICache>();
            services.RemoveAll<IJobQueue>();
            services.RemoveAll<IRateLimiter>();
            services.RemoveAll<IHealthProbe>();
            services.AddSingleton<IUserRepository>(Users);
            services.AddSingleton<INoteRepository>(Notes);
            services.AddSingleton<ICache>(Cache);
            services.AddSingleton<IJobQueue>(Jobs);
            services.AddSingleton<IRateLimiter>(Limiter);
            services.AddSingleton<IHealthProbe>(Database);
            services.AddSingleton<IHealthProbe>(Redis);
            services.AddSingleton<IHealthProbe>(Worker);
        });
    }

    public async Task<User> AddUserAsync(string email, string password = "password123",
        bool superuser = false, bool active = true)
    {
        var user = new User
        {
            Email = email,
            IsActive = active,
            IsSuperuser = superuser,
            HashedPassword = PasswordHasher.Hash(password),
        };
        await Users.AddAsync(user);
        return user;
    }

    public async Task<HttpClient> ClientAsync(string? email = null, string password = "password123")
    {
        var client = CreateClient();
        if (email is null) return client;

        var response = await client.PostAsync("/api/v1/base/login/access-token", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["username"] = email, ["password"] = password }));
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", body.GetProperty("access_token").GetString());
        return client;
    }

    public Task<HttpClient> AdminClientAsync() => ClientAsync(AdminEmail, AdminPassword);

    public async Task<(User User, HttpClient Client)> NewUserClientAsync(bool superuser = false)
    {
        var user = await AddUserAsync($"{Guid.NewGuid():N}@example.com", superuser: superuser);
        return (user, await ClientAsync(user.Email));
    }
}

/// <summary>The test app with some settings changed.</summary>
public sealed class ConfiguredApp(params (string Key, string Value)[] settings) : TestApp
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        foreach (var (key, value) in settings) builder.UseSetting(key, value);
    }
}

public static class HttpExtensions
{
    public static Task<JsonElement> BodyAsync(this HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>The payload of a successful envelope; any other body as it is.</summary>
    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage response)
    {
        var body = await response.BodyAsync();
        return body.ValueKind == JsonValueKind.Object
               && body.TryGetProperty("code", out var code) && code.ValueEquals("SUCCESS")
            ? body.GetProperty("data")
            : body;
    }

    /// <summary>The message of a failure.</summary>
    public static async Task<string> DetailAsync(this HttpResponseMessage response) =>
        (await response.BodyAsync()).GetProperty("meta").GetProperty("message").GetString()!;
}
