using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>Where a run stands: the record's word, its process, and how long an ended one stays in the list.</summary>
public sealed class RunStatusTests
{
    private const int NoProcess = 1_999_999_996;

    [Theory]
    [InlineData("completed", CodexRunStatus.Completed)]
    [InlineData("failed", CodexRunStatus.Failed)]
    [InlineData("cancelled", CodexRunStatus.Stopped)]
    public void An_ended_record_reads_as_its_status_word(string word, CodexRunStatus expected)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: word, completed: fx.Start.AddMinutes(7)));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(expected, run.Status);
        Assert.Equal(CodexFixture.Ms(fx.Start), run.StartedAtMs);
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(7)), run.EndedAtMs);
    }

    [Fact]
    public void A_run_carries_the_records_id_session_and_folder()
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> bare = fx.Job("task-bare");
        bare.Remove("sessionId");
        bare.Remove("workspaceRoot");
        fx.WriteJobs(fx.Job("task-full"), bare);

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal(CodexFixture.Session, CodexFixture.ById(runs, "task-full").SessionId);
        Assert.Equal(CodexFixture.Folder, CodexFixture.ById(runs, "task-full").Folder);
        Assert.Null(CodexFixture.ById(runs, "task-bare").SessionId);
        Assert.Equal(string.Empty, CodexFixture.ById(runs, "task-bare").Folder);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("queued")]
    public void A_record_that_runs_and_whose_process_lives_is_running(string word)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: word, pid: Environment.ProcessId));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Running, run.Status);
        Assert.Null(run.EndedAtMs);
    }

    [Fact]
    public void A_queued_run_that_has_not_started_counts_from_its_creation()
    {
        var fx = CodexFixture.CreateLive();
        Dictionary<string, object?> job = fx.Job(status: "queued", pid: Environment.ProcessId);
        job.Remove("startedAt");
        fx.WriteJobs(job);

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Running, run.Status);
        Assert.Equal(CodexFixture.Ms(fx.Start), run.StartedAtMs);
    }

    [Theory]
    [InlineData("running", NoProcess)]
    [InlineData("running", -4)]
    [InlineData("running", null)]
    [InlineData("queued", NoProcess)]
    [InlineData("queued", null)]
    public void A_record_that_runs_without_a_living_process_is_stopped(string word, int? pid)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: word, pid: pid));

        Assert.Equal(CodexRunStatus.Stopped, fx.ReadSingle().Status);
    }

    [Fact]
    public void A_younger_process_with_the_same_number_is_not_the_runs()
    {
        using Process self = Process.GetCurrentProcess();
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob(created: self.StartTime.ToUniversalTime().AddHours(-1)));

        Assert.Equal(CodexRunStatus.Stopped, fx.ReadSingle().Status);
    }

    [Theory]
    [InlineData(1, CodexRunStatus.Running)]
    [InlineData(55, CodexRunStatus.Running)]
    [InlineData(65, CodexRunStatus.Stopped)]
    public void A_process_is_the_runs_own_when_it_began_within_a_minute_after_it(int seconds, CodexRunStatus expected)
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: "running", created: process.StartedUtc.AddSeconds(-seconds), pid: process.Id));

        Assert.Equal(expected, fx.ReadSingle().Status);
    }

    [Fact]
    public void A_process_is_measured_by_the_start_of_its_run_not_by_the_creation()
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        Dictionary<string, object?> job = fx.Job(status: "running", created: process.StartedUtc.AddMinutes(-10), pid: process.Id);
        job["startedAt"] = CodexFixture.Iso(process.StartedUtc);
        fx.WriteJobs(job);

        Assert.Equal(CodexRunStatus.Running, fx.ReadSingle().Status);
    }

    [Fact]
    public void An_unknown_status_word_reads_as_completed()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: "paused", pid: Environment.ProcessId, completed: fx.Start.AddMinutes(7)));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Completed, run.Status);
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(7)), run.EndedAtMs);
    }

    [Fact]
    public void A_run_whose_process_goes_away_between_two_readings_is_stopped_in_the_second()
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: "running", pid: process.Id));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(CodexRunStatus.Running, Assert.Single(runs.Read(fx.Now)).Status);

        process.End();

        Assert.Equal(CodexRunStatus.Stopped, Assert.Single(runs.Read(fx.Now.AddSeconds(1))).Status);
    }

    [Fact]
    public void A_run_that_ends_between_two_readings_is_completed_in_the_second()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        fx.WriteJobs(fx.RunningJob(log: log, summary: "Please fix it"));
        ICodexRuns runs = fx.Reader();
        CodexRun first = Assert.Single(runs.Read(fx.Now));
        fx.WriteJobs(fx.Job(log: log, completed: fx.Now, summary: "Fixed."));

        CodexRun second = Assert.Single(runs.Read(fx.Now.AddSeconds(1)));

        Assert.Equal(CodexRunStatus.Running, first.Status);
        Assert.Null(first.EndedAtMs);
        Assert.Equal("Turn started.", first.Activity);
        Assert.Equal(string.Empty, first.Result);
        Assert.Equal(CodexRunStatus.Completed, second.Status);
        Assert.Equal(CodexFixture.Ms(fx.Now), second.EndedAtMs);
        Assert.Equal(string.Empty, second.Activity);
        Assert.Equal("Fixed.", second.Result);
    }

    [Fact]
    public void A_run_that_ended_longer_ago_than_the_maximum_age_is_left_out()
    {
        Assert.Equal(TimeSpan.FromHours(24), ICodexRuns.MaxAge);
        var fx = CodexFixture.Create();
        DateTime limit = fx.Now - ICodexRuns.MaxAge;
        fx.WriteJobs(
            fx.Job("task-recent"),
            fx.Job("task-just-kept", created: limit.AddHours(-1), completed: limit),
            fx.Job("task-too-old", "failed", created: limit.AddHours(-1), completed: limit.AddMilliseconds(-1)));
        ICodexRuns runs = fx.Reader();

        Assert.Equal(new[] { "task-just-kept", "task-recent" }, runs.Read(fx.Now).Select(r => r.Id).Order());
        Assert.Equal(new[] { "task-recent" }, runs.Read(fx.Now.AddMilliseconds(1)).Select(r => r.Id));
    }

    [Fact]
    public void A_run_that_runs_for_longer_than_the_maximum_age_stays()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());

        Assert.Equal(CodexRunStatus.Running, Assert.Single(fx.Reader().Read(fx.Now + ICodexRuns.MaxAge + TimeSpan.FromHours(6))).Status);
    }

    [Fact]
    public void The_runs_of_every_project_folder_are_listed()
    {
        var fx = CodexFixture.Create();
        fx.WriteState(CodexFixture.State(fx.Job("task-1"), fx.Job("task-2")), "demo-0a1b");
        fx.WriteState(CodexFixture.State(fx.Job("task-3", folder: @"C:\Projects\other")), "other-2c3d");

        Assert.Equal(new[] { "task-1", "task-2", "task-3" }, fx.Reader().Read(fx.Now).Select(r => r.Id).Order());
    }

    [Fact]
    public void A_job_dropped_from_the_records_is_no_longer_listed()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2"));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(2, runs.Read(fx.Now).Count);

        fx.WriteJobs(fx.Job("task-2"));

        Assert.Equal("task-2", Assert.Single(runs.Read(fx.Now)).Id);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("th-TH")]
    public void The_computers_culture_changes_nothing(string culture)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: "failed", thread: CodexFixture.Thread, error: "Insufficient quota"));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, prompt: "270102_093000_improve-it.md"));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));
        CodexRun expected = fx.ReadSingle();
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Assert.Equal(expected, fx.ReadSingle());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.Equal("Improve it", expected.Title);
    }
}
