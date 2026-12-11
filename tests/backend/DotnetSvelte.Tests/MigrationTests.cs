using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Db;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace DotnetSvelte.Tests;

/// <summary>Runs a test only when TEST_POSTGRES_URL names a Postgres server this suite may create databases on.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "TEST_POSTGRES_URL";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"{Variable} is not set (e.g. Host=localhost;Port=5432;Username=postgres;Password=...)";
    }
}

public class MigrationDecisionTests
{
    private static DbMigrationService.Migration File(string name, string sql) =>
        new(name, sql, DbMigrationService.Checksum(sql));

    [Fact]
    public void NothingChanged_IsNotDrift()
    {
        var files = new[] { File("0001_a.sql", "SELECT 1;") };

        Assert.Empty(DbMigrationService.Drift(files, new Dictionary<string, string> { ["0001_a.sql"] = files[0].Checksum }));
    }

    [Fact]
    public void AnEditedFile_AndAFileThatIsGone_AreDrift()
    {
        var files = new[] { File("0001_a.sql", "SELECT 1;") };
        var applied = new Dictionary<string, string>
        {
            ["0001_a.sql"] = DbMigrationService.Checksum("SELECT 0;"),
            ["0002_gone.sql"] = "x",
        };

        Assert.Equal(["0001_a.sql", "0002_gone.sql (no longer on disk)"], DbMigrationService.Drift(files, applied));
    }

    [Fact]
    public void ANewFile_IsNotDrift() =>
        Assert.Empty(DbMigrationService.Drift([File("0002_new.sql", "SELECT 2;")], new Dictionary<string, string>()));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void WithoutTheVariable_NothingIsWiped(string? configured) =>
        Assert.False(DbMigrationService.ResetAllowed(configured, "app"));

    [Fact]
    public void TheVariableMustNameThisDatabase()
    {
        Assert.True(DbMigrationService.ResetAllowed("app", "app"));
        Assert.True(DbMigrationService.ResetAllowed(" app ", "app"));

        var error = Assert.Throws<InvalidOperationException>(() => DbMigrationService.ResetAllowed("true", "app"));
        Assert.Contains("POSTGRES_DB", error.Message);
        Assert.Throws<InvalidOperationException>(() => DbMigrationService.ResetAllowed("other", "app"));
    }
}

/// <summary>The guard against a real database: skipped unless TEST_POSTGRES_URL is set.</summary>
public class MigrationGuardTests : IAsyncLifetime
{
    private string _admin = "";
    private string _database = "";
    private string _dir = "";

    public Task InitializeAsync()
    {
        _admin = Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable) ?? "";
        _database = "guard_" + Guid.NewGuid().ToString("N")[..12];
        _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), _database)).FullName;
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_admin.Length > 0)
        {
            NpgsqlConnection.ClearAllPools();
            await using var conn = new NpgsqlConnection(_admin);
            await conn.OpenAsync();
            await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE)", conn);
            await cmd.ExecuteNonQueryAsync();
        }
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private async Task CreateDatabaseAsync()
    {
        await using var conn = new NpgsqlConnection(_admin);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand($"CREATE DATABASE \"{_database}\"", conn);
        await cmd.ExecuteNonQueryAsync();
    }

    private Settings SettingsFor(string environment)
    {
        var b = new NpgsqlConnectionStringBuilder(_admin);
        return new Settings
        {
            Environment = environment,
            PostgresServer = b.Host!,
            PostgresPort = b.Port,
            PostgresUser = b.Username!,
            PostgresPassword = b.Password ?? "",
            PostgresDb = _database,
        };
    }

    private Task StartAsync(string environment, string? reset = null)
    {
        var values = new Dictionary<string, string?> { ["MIGRATIONS_DIR"] = _dir };
        if (reset is not null) values[DbMigrationService.ResetVariable] = reset;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new DbMigrationService(SettingsFor(environment), config, NullLogger<DbMigrationService>.Instance)
            .StartAsync(default);
    }

    private Task Write(string name, string sql) => System.IO.File.WriteAllTextAsync(Path.Combine(_dir, name), sql);

    private async Task<long> RowsAsync()
    {
        await using var conn = new NpgsqlConnection(SettingsFor("local").ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM guard_t", conn);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    [PostgresFact]
    public async Task AnEditedMigration_StopsAProductionStart_AndTheVariableWipesAndReappliesIt()
    {
        await CreateDatabaseAsync();
        await Write("0001_t.sql", "CREATE TABLE IF NOT EXISTS guard_t (id int); INSERT INTO guard_t VALUES (1);");
        await StartAsync("production");
        await StartAsync("production"); // unchanged: a second start is a no-op
        Assert.Equal(1, await RowsAsync());

        await Write("0001_t.sql", "CREATE TABLE IF NOT EXISTS guard_t (id int); INSERT INTO guard_t VALUES (1), (2);");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync("production"));
        Assert.Contains("0001_t.sql", refused.Message);
        Assert.Equal(1, await RowsAsync()); // refusing touched nothing

        await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync("production", reset: "some_other_db"));
        Assert.Equal(1, await RowsAsync());

        await StartAsync("production", reset: _database);
        Assert.Equal(2, await RowsAsync()); // dropped and applied again from the edited file
    }

    [PostgresFact]
    public async Task TheVariableDoesNothingWhileNoMigrationHasDrifted()
    {
        await CreateDatabaseAsync();
        await Write("0001_t.sql", "CREATE TABLE IF NOT EXISTS guard_t (id int); INSERT INTO guard_t VALUES (1);");
        await StartAsync("production", reset: _database);

        await StartAsync("production", reset: _database);

        Assert.Equal(1, await RowsAsync());
    }
}
