using System;
using System.Collections.Generic;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>The last sign of life of a run, and the end of one whose process is gone.</summary>
public sealed class RunTimesTests
{
    [Theory]
    [InlineData(5, 9, 9)]
    [InlineData(9, 5, 9)]
    [InlineData(5, null, 5)]
    [InlineData(null, 5, 5)]
    [InlineData(null, null, 0)]
    public void A_running_run_was_active_at_the_later_write_to_its_log_and_conversation(int? log, int? conversation, int expected)
    {
        var fx = CodexFixture.CreateLive();
        WriteRun(fx, fx.RunningJob(thread: CodexFixture.Thread), fx.Start, log, conversation);

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Running, run.Status);
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(expected)), run.ActiveAtMs);
        Assert.Null(run.EndedAtMs);
    }

    [Fact]
    public void A_running_run_is_active_again_when_its_log_grows()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."), fx.Start.AddMinutes(1));
        fx.WriteJobs(fx.RunningJob(log: log));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(1)), Assert.Single(runs.Read(fx.Now)).ActiveAtMs);

        fx.Append(log, fx.LogLine("Editing 2 files."), fx.Start.AddMinutes(8));

        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(8)), Assert.Single(runs.Read(fx.Now)).ActiveAtMs);
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public void An_ended_run_was_last_active_at_its_end(string word)
    {
        var fx = CodexFixture.Create();
        WriteRun(fx, fx.Job(status: word, thread: CodexFixture.Thread, completed: fx.Start.AddMinutes(6)), fx.Start, 15, 4);

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(6)), run.EndedAtMs);
        Assert.Equal(run.EndedAtMs, run.ActiveAtMs);
    }

    [Theory]
    [InlineData(5, 9, 9)]
    [InlineData(9, 5, 9)]
    [InlineData(5, null, 5)]
    [InlineData(null, 5, 5)]
    [InlineData(null, null, 0)]
    public void A_run_whose_process_is_gone_ended_at_its_last_sign_of_life(int? log, int? conversation, int expected)
    {
        var fx = CodexFixture.Create();
        WriteRun(fx, fx.Job(status: "running", thread: CodexFixture.Thread), fx.Start, log, conversation);

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Stopped, run.Status);
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(expected)), run.EndedAtMs);
        Assert.Equal(run.EndedAtMs, run.ActiveAtMs);
    }

    [Fact]
    public void A_run_whose_process_is_gone_is_left_out_by_its_last_sign_of_life_not_by_its_start()
    {
        var fx = CodexFixture.Create();
        DateTime start = fx.Now.AddHours(-40);
        DateTime limit = fx.Now - ICodexRuns.MaxAge;
        fx.WriteJobs(
            fx.Job("task-kept", "running", start, log: fx.WriteLog(fx.LogLine("Kept."), limit, "task-kept.log")),
            fx.Job("task-old", "running", start, log: fx.WriteLog(fx.LogLine("Old."), limit.AddSeconds(-1), "task-old.log")),
            fx.Job("task-silent", "running", start));

        CodexRun run = fx.ReadSingle();

        Assert.Equal("task-kept", run.Id);
        Assert.Equal(CodexFixture.Ms(limit), run.EndedAtMs);
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    [InlineData("paused")]
    public void An_ended_record_without_the_time_of_its_end_ended_when_it_was_last_updated(string word)
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> job = fx.Job(status: word);
        job["completedAt"] = null;
        job["updatedAt"] = CodexFixture.Iso(fx.Start.AddMinutes(3));
        fx.WriteJobs(job);
        ICodexRuns runs = fx.Reader();

        CodexRun run = Assert.Single(runs.Read(fx.Now));

        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(3)), run.EndedAtMs);
        Assert.Equal(run.EndedAtMs, run.ActiveAtMs);
        Assert.Single(runs.Read(fx.Start.AddMinutes(3) + ICodexRuns.MaxAge));
        Assert.Empty(runs.Read(fx.Start.AddMinutes(4) + ICodexRuns.MaxAge));
    }

    // The write times, in minutes after the start; null writes no such file.
    private static void WriteRun(CodexFixture fx, Dictionary<string, object?> job, DateTime start, int? log, int? conversation)
    {
        if (log is not null) job["logFile"] = fx.WriteLog(fx.LogLine("Turn started."), start.AddMinutes(log.Value));
        if (conversation is not null) fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)), at: start.AddMinutes(conversation.Value));
        fx.WriteJobs(job);
    }
}
