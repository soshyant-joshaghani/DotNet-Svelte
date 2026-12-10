using System.Security.Cryptography;
using System.Text;
using DotnetSvelte.Core.Config;
using Npgsql;

namespace DotnetSvelte.Core.Db;

/// <summary>
/// Applies <c>migrations/*.sql</c> in name order when the API starts, each once and in its own transaction, and
/// records a checksum of what ran (CONTRACT.md).
/// </summary>
public sealed class DbMigrationService(Settings settings, IConfiguration config, ILogger<DbMigrationService> log)
    : IHostedService
{
    private const long AdvisoryLockKey = 727_274_001;

    private sealed record Migration(string Name, string Sql, string Checksum);

    public async Task StartAsync(CancellationToken ct)
    {
        var dir = FindMigrationsDir()
            ?? throw new DirectoryNotFoundException("migrations directory not found; set MIGRATIONS_DIR");
        var files = await ReadAsync(dir, ct);

        // One instance migrates at a time. The lock belongs to this unpooled session, so closing it releases it.
        await using var conn = await OpenAsync(ct);
        await Run(conn, $"SELECT pg_advisory_lock({AdvisoryLockKey})", ct);
        await Run(conn,
            "CREATE TABLE IF NOT EXISTS schema_migrations "
            + "(name text PRIMARY KEY, checksum text NOT NULL, applied_at timestamptz NOT NULL DEFAULT now())",
            ct);

        var applied = await AppliedAsync(conn, ct);
        Verify(files, applied);
        foreach (var file in files.Where(f => !applied.ContainsKey(f.Name)))
            await ApplyAsync(conn, file, ct);
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    /// <summary>The same value on every machine: line endings and a byte-order mark do not count.</summary>
    public static string Checksum(string sql)
    {
        var normalised = sql.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
    }

    private static async Task<List<Migration>> ReadAsync(string dir, CancellationToken ct)
    {
        var files = new List<Migration>();
        foreach (var path in Directory.GetFiles(dir, "*.sql").OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var sql = await File.ReadAllTextAsync(path, ct);
            files.Add(new Migration(Path.GetFileName(path), sql, Checksum(sql)));
        }
        return files;
    }

    private static async Task<Dictionary<string, string>> AppliedAsync(NpgsqlConnection conn, CancellationToken ct)
    {
        var applied = new Dictionary<string, string>(StringComparer.Ordinal);
        await using var cmd = new NpgsqlCommand("SELECT name, checksum FROM schema_migrations", conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct)) applied[reader.GetString(0)] = reader.GetString(1);
        return applied;
    }

    /// <summary>A file runs once, so an edit to one that has run would never reach this database.</summary>
    private void Verify(List<Migration> files, Dictionary<string, string> applied)
    {
        var gone = applied.Keys.Except(files.Select(f => f.Name)).Order(StringComparer.Ordinal).ToList();
        if (gone.Count > 0)
            log.LogWarning("applied migrations that have no file any more: {Names}", string.Join(", ", gone));

        var edited = files
            .Where(f => applied.TryGetValue(f.Name, out var checksum) && checksum != f.Checksum)
            .Select(f => f.Name)
            .ToList();
        if (edited.Count == 0) return;

        var names = string.Join(", ", edited);
        if (!settings.IsLocal)
            throw new InvalidOperationException(
                $"Migrations were edited after they ran: {names}. Restore them and put the change in a new file.");
        log.LogWarning("migrations were edited after they ran: {Names}. Reset the local database to apply them.", names);
    }

    private async Task ApplyAsync(NpgsqlConnection conn, Migration file, CancellationToken ct)
    {
        log.LogInformation("applying migration {Name}", file.Name);
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var cmd = new NpgsqlCommand(file.Sql, conn, tx))
            await cmd.ExecuteNonQueryAsync(ct);
        await using (var cmd = new NpgsqlCommand(
            "INSERT INTO schema_migrations (name, checksum) VALUES (@name, @checksum)", conn, tx))
        {
            cmd.Parameters.AddWithValue("name", file.Name);
            cmd.Parameters.AddWithValue("checksum", file.Checksum);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken ct)
    {
        // No command timeout: a migration may rightly take longer than a request.
        var connectionString = new NpgsqlConnectionStringBuilder(settings.ConnectionString)
        {
            Pooling = false,
            CommandTimeout = 0,
        }.ConnectionString;

        for (var attempt = 1; ; attempt++)
        {
            var conn = new NpgsqlConnection(connectionString);
            try
            {
                await conn.OpenAsync(ct);
                return conn;
            }
            catch (Exception ex) when (attempt < 30 && !ct.IsCancellationRequested)
            {
                await conn.DisposeAsync();
                log.LogWarning("database not ready ({Message}); retry {Attempt}/30", ex.Message, attempt);
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
    }

    private static async Task Run(NpgsqlConnection conn, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private string? FindMigrationsDir()
    {
        var configured = config["MIGRATIONS_DIR"];
        if (!string.IsNullOrWhiteSpace(configured)) return Directory.Exists(configured) ? configured : null;

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (var i = 0; i < 4 && dir is not null; i++, dir = dir.Parent)
        {
            foreach (var candidate in new[] { "migrations", Path.Combine("backend", "migrations") })
            {
                var path = Path.Combine(dir.FullName, candidate);
                if (Directory.Exists(path)) return path;
            }
        }
        return null;
    }
}
