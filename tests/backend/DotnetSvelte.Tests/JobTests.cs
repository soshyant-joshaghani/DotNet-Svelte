using System.Text.Json;
using DotnetSvelte.Core.Config;
using DotnetSvelte.Core.Db;
using DotnetSvelte.Core.Jobs;
using Microsoft.Extensions.Logging.Abstractions;

namespace DotnetSvelte.Tests;

public class JobTests
{
    private sealed class FakeTasks : IJobTasks
    {
        public int Runs { get; private set; }
        public bool Failing { get; init; }

        public bool TryGet(string name, out Func<JsonElement, Task> task)
        {
            task = _ =>
            {
                Runs++;
                return Failing ? throw new InvalidOperationException("boom") : Task.CompletedTask;
            };
            return name == "ping";
        }
    }

    private static Task<JobOutcome> Process(FakeTasks tasks, string payload) =>
        new JobProcessor(tasks, NullLogger<JobProcessor>.Instance).ProcessAsync(payload);

    private static string Payload(string task = "ping", int? attempt = null, DateTime? notBefore = null) =>
        JsonSerializer.Serialize(
            new JobMessage("job-1", task, JsonSerializer.SerializeToElement(new { message = "hi" }), DateTime.UtcNow)
            {
                Attempt = attempt,
                NotBefore = notBefore,
            },
            Json.Options);

    [Fact]
    public async Task ASuccessfulJob_IsDone()
    {
        var tasks = new FakeTasks();

        Assert.IsType<JobOutcome.Done>(await Process(tasks, Payload()));
        Assert.Equal(1, tasks.Runs);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"id":"1","task":"nope","args":{},"enqueued_at":"2026-01-01T00:00:00Z"}""")]
    public async Task AJobNobodyCanRun_GoesStraightToTheDeadList(string payload)
    {
        var dead = Assert.IsType<JobOutcome.Dead>(await Process(new FakeTasks(), payload));

        Assert.Equal(payload, dead.Payload);
    }

    [Theory]
    [InlineData(null, 1, 5)]
    [InlineData(1, 2, 25)]
    [InlineData(2, 3, 125)]
    public async Task AFailedJob_IsRetriedLaterEachTime(int? failedBefore, int attempt, int seconds)
    {
        var started = DateTime.UtcNow;

        var retry = Assert.IsType<JobOutcome.Retry>(
            await Process(new FakeTasks { Failing = true }, Payload(attempt: failedBefore)));

        Assert.Equal(attempt, retry.Job.Attempt);
        Assert.Equal("boom", retry.Job.LastError);
        Assert.InRange(retry.Job.NotBefore!.Value - started,
            TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(seconds + 5));
    }

    [Fact]
    public async Task AfterTheLastRetry_TheJobIsKeptWithItsError()
    {
        var dead = Assert.IsType<JobOutcome.Dead>(
            await Process(new FakeTasks { Failing = true }, Payload(attempt: JobProtocol.MaxRetries)));

        var kept = JsonSerializer.Deserialize<JobMessage>(dead.Payload, Json.Options)!;
        Assert.Equal(JobProtocol.MaxRetries + 1, kept.Attempt);
        Assert.Equal("boom", kept.LastError);
    }

    [Fact]
    public async Task ARetryThatIsNotDue_IsNotRun()
    {
        var tasks = new FakeTasks();

        var outcome = await Process(tasks, Payload(attempt: 1, notBefore: DateTime.UtcNow.AddMinutes(1)));

        Assert.IsType<JobOutcome.NotDue>(outcome);
        Assert.Equal(0, tasks.Runs);
    }

    [Fact]
    public void MigrationChecksum_IgnoresLineEndingsAndByteOrderMark()
    {
        var checksum = DbMigrationService.Checksum("SELECT 1;\nSELECT 2;\n");

        Assert.Equal(checksum, DbMigrationService.Checksum("﻿SELECT 1;\r\nSELECT 2;\r\n"));
        Assert.NotEqual(checksum, DbMigrationService.Checksum("SELECT 1;\nSELECT 3;\n"));
    }
}
