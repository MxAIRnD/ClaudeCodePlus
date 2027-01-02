using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>
/// How soon a change of a project's records is told: in the next reading, and for a project whose
/// records were not written for a day at the latest <see cref="ICodexRuns.IdleLookEvery"/> after
/// the last look at it.
/// </summary>
public sealed class IdleProjectsTests
{
    private const string Idle = "idle-0a1b";
    private const string Busy = "busy-2c3d";

    private static string WriteIdle(CodexFixture fx)
    {
        DateTime written = fx.Now - ICodexRuns.MaxAge - TimeSpan.FromHours(1);
        return fx.WriteState(CodexFixture.State(fx.Job("task-old", created: written.AddMinutes(-10), completed: written)), Idle, written);
    }

    private static IEnumerable<string> Ids(IReadOnlyList<CodexRun> runs) => runs.Select(r => r.Id).Order(StringComparer.Ordinal);

    [Fact]
    public void A_new_run_of_an_idle_project_is_told_five_seconds_after_the_last_look_at_the_latest()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), ICodexRuns.IdleLookEvery);
        var fx = CodexFixture.Create();
        WriteIdle(fx);
        ICodexRuns runs = fx.Reader();
        Assert.Empty(runs.Read(fx.Now));

        fx.WriteState(CodexFixture.State(fx.Job("task-new")), Idle, fx.Now);
        // These may tell of it or not, and must not put the look off.
        for (int second = 1; second < 5; second++) runs.Read(fx.Now.AddSeconds(second));

        Assert.Equal(new[] { "task-new" }, Ids(runs.Read(fx.Now + ICodexRuns.IdleLookEvery)));
    }

    [Fact]
    public void A_change_of_a_project_that_is_not_idle_is_told_in_the_next_reading()
    {
        var fx = CodexFixture.Create();
        DateTime written = fx.Now - ICodexRuns.MaxAge + TimeSpan.FromMinutes(1);
        fx.WriteState(CodexFixture.State(fx.Job("task-1", created: written.AddMinutes(-10), completed: written)), Busy, written);
        ICodexRuns runs = fx.Reader();
        Assert.Equal(new[] { "task-1" }, Ids(runs.Read(fx.Now)));

        fx.WriteState(CodexFixture.State(fx.Job("task-2")), Busy, fx.Now);

        Assert.Equal(new[] { "task-2" }, Ids(runs.Read(fx.Now)));
    }

    [Fact]
    public void An_idle_project_with_a_new_run_is_idle_no_more()
    {
        var fx = CodexFixture.Create();
        WriteIdle(fx);
        ICodexRuns runs = fx.Reader();
        runs.Read(fx.Now);
        fx.WriteState(CodexFixture.State(fx.Job("task-1")), Idle, fx.Now);
        DateTime later = fx.Now + ICodexRuns.IdleLookEvery;
        Assert.Equal(new[] { "task-1" }, Ids(runs.Read(later)));

        fx.WriteState(CodexFixture.State(fx.Job("task-1"), fx.Job("task-2")), Idle, later);

        Assert.Equal(new[] { "task-1", "task-2" }, Ids(runs.Read(later)));
    }

    [Fact]
    public void A_busy_project_is_not_held_up_by_an_idle_one()
    {
        var fx = CodexFixture.Create();
        WriteIdle(fx);
        fx.WriteState(CodexFixture.State(fx.Job("task-1")), Busy, fx.Now);
        ICodexRuns runs = fx.Reader();
        Assert.Equal(new[] { "task-1" }, Ids(runs.Read(fx.Now)));

        fx.WriteState(CodexFixture.State(fx.Job("task-idle")), Idle, fx.Now);
        fx.WriteState(CodexFixture.State(fx.Job("task-1"), fx.Job("task-2")), Busy, fx.Now.AddSeconds(1));

        Assert.Equal(new[] { "task-1", "task-2" }, Ids(runs.Read(fx.Now.AddSeconds(1))).Where(id => id != "task-idle"));
        Assert.Equal(new[] { "task-1", "task-2", "task-idle" }, Ids(runs.Read(fx.Now + ICodexRuns.IdleLookEvery)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_first_run_of_a_new_project_is_told_in_the_next_reading(bool isFolderThereBefore)
    {
        var fx = CodexFixture.Create();
        WriteIdle(fx);
        if (isFolderThereBefore) Directory.CreateDirectory(Path.Combine(fx.StateRoot, Busy));
        ICodexRuns runs = fx.Reader();
        Assert.Empty(runs.Read(fx.Now));

        fx.WriteState(CodexFixture.State(fx.Job("task-1")), Busy, fx.Now);

        Assert.Equal(new[] { "task-1" }, Ids(runs.Read(fx.Now)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Records_of_an_idle_project_that_cannot_be_read_at_the_look_are_read_by_the_next_call(bool isHeld)
    {
        var fx = CodexFixture.Create();
        WriteIdle(fx);
        ICodexRuns runs = fx.Reader();
        runs.Read(fx.Now);
        DateTime look = fx.Now + ICodexRuns.IdleLookEvery;
        string file = fx.WriteState(isHeld ? CodexFixture.State(fx.Job("task-new")) : string.Empty, Idle, look);

        using (isHeld ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None) : null)
        {
            Assert.Empty(runs.Read(look));
        }

        if (!isHeld) fx.WriteState(CodexFixture.State(fx.Job("task-new")), Idle, look);
        Assert.Equal(new[] { "task-new" }, Ids(runs.Read(look)));
    }

    [Fact]
    public void A_run_that_runs_for_over_a_day_is_followed_in_every_reading()
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        DateTime now = fx.Now + ICodexRuns.MaxAge + TimeSpan.FromHours(6);
        string log = fx.WriteLog(fx.LogLine("Turn started."), now.AddMinutes(-2));
        fx.WriteJobs(fx.Job(status: "running", pid: process.Id, log: log));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("Turn started.", Assert.Single(runs.Read(now)).Activity);

        fx.Append(log, fx.LogLine("Editing 2 files."), now.AddMinutes(-1));
        Assert.Equal("Editing 2 files.", Assert.Single(runs.Read(now)).Activity);

        process.End();
        CodexRun run = Assert.Single(runs.Read(now));
        Assert.Equal(CodexRunStatus.Stopped, run.Status);
        Assert.Equal(CodexFixture.Ms(now.AddMinutes(-1)), run.EndedAtMs);
    }
}
