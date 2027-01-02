using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>Title, model and effort from the launch log: which line belongs to which run, and how the log is read.</summary>
public sealed class LaunchLogTests
{
    private static string TitleWith(CodexFixture fx, params string[] launches)
    {
        fx.WriteJobs(fx.Job());
        fx.WriteLaunches(launches);
        return fx.ReadSingle().Title;
    }

    [Fact]
    public void A_launch_gives_its_run_title_model_and_effort()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddMilliseconds(300)));

        CodexRun run = fx.ReadSingle();

        Assert.Equal("Fix the login", run.Title);
        Assert.Equal("gpt-6.3-astra", run.Model);
        Assert.Equal("xhigh", run.Effort);
    }

    [Theory]
    [InlineData("270102_093000_fix-the-login.md", "Fix the login")]
    [InlineData("270102_093000_fix_the-login.md", "Fix the login")]
    [InlineData("270102_093000_Fix the NVIDIA app.md", "Fix the NVIDIA app")]
    [InlineData("review_notes.md", "Review notes")]
    [InlineData("2027_plan.md", "2027 plan")]
    [InlineData(@"270102_093000_folder\second-look.md", "Second look")]
    public void The_title_is_the_prompt_files_name_in_words_without_its_time_stamp(string prompt, string expected)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(expected, TitleWith(fx, CodexFixture.Launch(fx.Start, prompt)));
    }

    [Fact]
    public void A_launch_without_a_prompt_file_gives_model_and_effort_but_no_title()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, prompt: null, text: "my private words"));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(ICodexRuns.UntitledRun, run.Title);
        Assert.Equal("gpt-6.3-astra", run.Model);
        Assert.Equal("xhigh", run.Effort);
        Assert.DoesNotContain("private", run.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_launch_that_names_no_model_or_effort_leaves_them_unknown()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, model: null, effort: null));

        CodexRun run = fx.ReadSingle();

        Assert.Equal("Fix the login", run.Title);
        Assert.Null(run.Model);
        Assert.Null(run.Effort);
    }

    [Fact]
    public void Without_a_launch_log_a_run_is_called_Codex_Task()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());

        CodexRun run = fx.ReadSingle();

        Assert.Equal("Codex Task", run.Title);
        Assert.Null(run.Model);
        Assert.Null(run.Effort);
    }

    [Theory]
    [InlineData(@"C:\Projects\demo", @"C:\Projects\demo")]
    [InlineData(@"C:\Projects\demo", @"C:\Projects\demo\src\deep")]
    [InlineData(@"C:\Projects\demo", @"c:\projects\DEMO")]
    [InlineData(@"C:\Projects\demo", "C:/Projects/demo/src")]
    [InlineData("C:/Projects/demo", @"C:\Projects\demo")]
    [InlineData(@"C:\Projects\demo", @"C:\Projects\demo\")]
    [InlineData(@"C:\Projects\demo\", @"C:\Projects\demo")]
    public void A_launch_in_the_runs_folder_or_below_it_is_the_runs(string runs, string launched)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(folder: runs));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, cwd: launched));

        Assert.Equal("Fix the login", fx.ReadSingle().Title);
    }

    [Theory]
    [InlineData(@"C:\Projects\demo-two")]
    [InlineData(@"C:\Projects\dem")]
    [InlineData(@"C:\Projects")]
    [InlineData(@"D:\Projects\demo")]
    public void A_launch_in_another_folder_is_not_the_runs(string launched)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(ICodexRuns.UntitledRun, TitleWith(fx, CodexFixture.Launch(fx.Start, cwd: launched)));
    }

    [Fact]
    public void The_folder_a_launch_names_in_its_arguments_goes_before_the_one_it_was_made_in()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", folder: @"C:\Projects\other"));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, cwd: @"C:\Projects\other", folderArgument: CodexFixture.Folder));

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal("Fix the login", CodexFixture.ById(runs, "task-1").Title);
        Assert.Equal(ICodexRuns.UntitledRun, CodexFixture.ById(runs, "task-2").Title);
    }

    [Theory]
    [InlineData(10_000, true)]
    [InlineData(-10_000, true)]
    [InlineData(10_001, false)]
    [InlineData(-10_001, false)]
    public void A_launch_is_the_runs_within_ten_seconds_of_its_creation(int milliseconds, bool isJoined)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(
            isJoined ? "Fix the login" : ICodexRuns.UntitledRun,
            TitleWith(fx, CodexFixture.Launch(fx.Start.AddMilliseconds(milliseconds))));
    }

    [Fact]
    public void The_time_that_counts_is_the_creation_not_the_start()
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> job = fx.Job();
        job["startedAt"] = CodexFixture.Iso(fx.Start.AddMinutes(1));
        fx.WriteJobs(job);
        fx.WriteLaunches(CodexFixture.Launch(fx.Start), CodexFixture.Launch(fx.Start.AddMinutes(1), "other.md"));

        CodexRun run = fx.ReadSingle();

        Assert.Equal("Fix the login", run.Title);
        Assert.Equal(CodexFixture.Ms(fx.Start.AddMinutes(1)), run.StartedAtMs);
    }

    [Fact]
    public void Of_several_launches_the_closest_is_the_runs()
    {
        var fx = CodexFixture.Create();

        Assert.Equal("Near", TitleWith(
            fx,
            CodexFixture.Launch(fx.Start.AddSeconds(-5), "early.md"),
            CodexFixture.Launch(fx.Start.AddSeconds(1), "near.md"),
            CodexFixture.Launch(fx.Start.AddSeconds(4), "late.md")));
    }

    [Theory]
    [InlineData("close")]
    [InlineData("spawn-error")]
    public void A_line_about_something_else_than_a_launch_names_no_run(string happened)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(ICodexRuns.UntitledRun, TitleWith(fx, CodexFixture.Launch(fx.Start, happened: happened)));
    }

    [Fact]
    public void Two_runs_started_together_are_told_apart_by_their_processes_and_stay_so_after_they_end()
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        DateTime second = fx.Start.AddSeconds(1);
        fx.WriteJobs(fx.RunningJob("task-1"), fx.Job("task-2", "running", second, pid: process.Id));
        // By time alone each run would get the other's line.
        fx.WriteLaunches(
            CodexFixture.Launch(fx.Start.AddMilliseconds(100), "two.md", childPid: process.Id),
            CodexFixture.Launch(second.AddMilliseconds(100), "one.md", childPid: Environment.ProcessId));
        ICodexRuns runs = fx.Reader();

        IReadOnlyList<CodexRun> running = runs.Read(fx.Now);
        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", created: second));
        IReadOnlyList<CodexRun> ended = runs.Read(fx.Now.AddSeconds(1));

        Assert.All(running, r => Assert.Equal(CodexRunStatus.Running, r.Status));
        Assert.Equal("One", CodexFixture.ById(running, "task-1").Title);
        Assert.Equal("Two", CodexFixture.ById(running, "task-2").Title);
        Assert.All(ended, r => Assert.Equal(CodexRunStatus.Completed, r.Status));
        Assert.Equal("One", CodexFixture.ById(ended, "task-1").Title);
        Assert.Equal("Two", CodexFixture.ById(ended, "task-2").Title);
    }

    [Fact]
    public void A_running_run_is_untitled_until_the_line_of_its_own_process_is_there()
    {
        using var process = new WaitingProcess();
        var fx = CodexFixture.CreateLive();
        string other = CodexFixture.Launch(fx.Start.AddMilliseconds(100), "two.md", childPid: process.Id);
        fx.WriteJobs(fx.RunningJob("task-1"));
        fx.WriteLaunches(other);
        ICodexRuns runs = fx.Reader();

        CodexRun alone = Assert.Single(runs.Read(fx.Now));
        Assert.Equal(CodexRunStatus.Running, alone.Status);
        Assert.Equal(ICodexRuns.UntitledRun, alone.Title);
        Assert.Null(alone.Model);
        Assert.Null(alone.Effort);

        fx.WriteJobs(fx.RunningJob("task-1"), fx.Job("task-2", "running", pid: process.Id));
        fx.AppendLaunches(CodexFixture.Launch(fx.Start.AddMilliseconds(900), "one.md", childPid: Environment.ProcessId));
        IReadOnlyList<CodexRun> both = runs.Read(fx.Now.AddSeconds(1));

        Assert.Equal("One", CodexFixture.ById(both, "task-1").Title);
        Assert.Equal("Two", CodexFixture.ById(both, "task-2").Title);
    }

    [Fact]
    public void A_background_launch_may_have_been_made_by_another_process()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, isBackground: true));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Running, run.Status);
        Assert.Equal("Fix the login", run.Title);
        Assert.Equal("gpt-6.3-astra", run.Model);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_runs_own_line_goes_before_a_closer_background_one(bool isOwnFirst)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());
        string own = CodexFixture.Launch(fx.Start.AddSeconds(2), "own.md", childPid: Environment.ProcessId);
        string closer = CodexFixture.Launch(fx.Start, "closer.md", isBackground: true);
        fx.WriteLaunches(isOwnFirst ? new[] { own, closer } : new[] { closer, own });

        Assert.Equal("Own", fx.ReadSingle().Title);
    }

    [Theory]
    [InlineData(1_999_999_996, false, "Fix the login")]
    [InlineData(4_004, true, "Fix the login")]
    [InlineData(4_004, false, ICodexRuns.UntitledRun)]
    public void A_run_whose_process_is_gone_does_not_borrow_anothers_line(int childPid, bool isBackground, string expected)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: "running", pid: 1_999_999_996));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, childPid: childPid, isBackground: isBackground));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Stopped, run.Status);
        Assert.Equal(expected, run.Title);
    }

    [Theory]
    [InlineData(CodexFixture.Folder, 11)]
    [InlineData(@"C:\Projects\other", 0)]
    public void The_process_alone_does_not_join_a_launch_to_a_run(string launched, int seconds)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddSeconds(seconds), cwd: launched, childPid: Environment.ProcessId));

        Assert.Equal(ICodexRuns.UntitledRun, fx.ReadSingle().Title);
    }

    [Fact]
    public void A_run_that_was_untitled_while_it_ran_goes_by_folder_and_time_once_it_ended()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(ICodexRuns.UntitledRun, Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteJobs(fx.Job());

        Assert.Equal("Fix the login", Assert.Single(runs.Read(fx.Now.AddSeconds(1))).Title);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_ended_run_does_not_take_the_line_of_the_one_that_runs(bool isEndedFirst)
    {
        var fx = CodexFixture.CreateLive();
        Dictionary<string, object?> ended = fx.Job("task-ended");
        Dictionary<string, object?> running = fx.RunningJob("task-running", fx.Start.AddSeconds(1));
        fx.WriteJobs(isEndedFirst ? new[] { ended, running } : new[] { running, ended });
        fx.WriteLaunches(
            CodexFixture.Launch(fx.Start.AddMilliseconds(100), "running.md", childPid: Environment.ProcessId),
            CodexFixture.Launch(fx.Start.AddMilliseconds(1_100), "ended.md"));

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal("Running", CodexFixture.ById(runs, "task-running").Title);
        Assert.Equal("Ended", CodexFixture.ById(runs, "task-ended").Title);
    }

    [Fact]
    public void Two_ended_runs_of_one_folder_get_each_its_closest_launch()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-2", created: fx.Start.AddSeconds(3)), fx.Job("task-1"));
        fx.WriteLaunches(
            CodexFixture.Launch(fx.Start.AddMilliseconds(200), "one.md"),
            CodexFixture.Launch(fx.Start.AddMilliseconds(3_200), "two.md"));

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal("One", CodexFixture.ById(runs, "task-1").Title);
        Assert.Equal("Two", CodexFixture.ById(runs, "task-2").Title);
    }

    [Fact]
    public void No_launch_names_two_runs()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", created: fx.Start.AddSeconds(2)));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddSeconds(1)));

        Assert.Equal(new[] { ICodexRuns.UntitledRun, "Fix the login" }, fx.Reader().Read(fx.Now).Select(r => r.Title).Order());
    }

    [Fact]
    public void A_launch_taken_in_one_reading_is_not_given_to_a_run_that_comes_later()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, "one.md"));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("One", Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", created: fx.Start.AddSeconds(2)));
        Assert.Equal(ICodexRuns.UntitledRun, CodexFixture.ById(runs.Read(fx.Now), "task-2").Title);

        fx.AppendLaunches(CodexFixture.Launch(fx.Start.AddSeconds(2), "two.md"));
        IReadOnlyList<CodexRun> last = runs.Read(fx.Now);
        Assert.Equal("One", CodexFixture.ById(last, "task-1").Title);
        Assert.Equal("Two", CodexFixture.ById(last, "task-2").Title);
    }

    [Fact]
    public void A_line_finished_between_two_readings_is_read_in_the_second()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        string line = CodexFixture.Launch(fx.Start);
        fx.Write(fx.LaunchLog, CodexFixture.Launch(fx.Start.AddHours(-1), "other.md") + "\n" + line[..40]);
        ICodexRuns runs = fx.Reader();
        Assert.Equal(ICodexRuns.UntitledRun, Assert.Single(runs.Read(fx.Now)).Title);

        fx.Append(fx.LaunchLog, line[40..] + "\n");

        Assert.Equal("Fix the login", Assert.Single(runs.Read(fx.Now)).Title);
    }

    [Fact]
    public void A_log_that_appears_later_is_read_then()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        ICodexRuns runs = fx.Reader();
        Assert.Equal(ICodexRuns.UntitledRun, Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteLaunches(CodexFixture.Launch(fx.Start));

        Assert.Equal("Fix the login", Assert.Single(runs.Read(fx.Now)).Title);
    }

    [Fact]
    public void A_log_cut_or_replaced_by_a_shorter_one_is_read_from_its_start()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddHours(-1), "old.md"), CodexFixture.Launch(fx.Start, "one.md"));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("One", Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", created: fx.Start.AddMinutes(1)));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddMinutes(1), "two.md"));

        Assert.Equal("Two", CodexFixture.ById(runs.Read(fx.Now), "task-2").Title);
    }

    [Fact]
    public void A_launch_read_before_the_log_was_cut_still_names_a_run_that_comes_later()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-0", created: fx.Start.AddHours(-1)));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddHours(-1), "zero.md"), CodexFixture.Launch(fx.Start, "one.md"));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("Zero", Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddHours(1), "new.md"));
        runs.Read(fx.Now);
        fx.WriteJobs(fx.Job("task-0", created: fx.Start.AddHours(-1)), fx.Job("task-1"));

        Assert.Equal("One", CodexFixture.ById(runs.Read(fx.Now), "task-1").Title);
    }

    [Fact]
    public void A_line_read_again_from_a_cut_log_names_no_second_run()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"));
        string line = CodexFixture.Launch(fx.Start, "one.md");
        fx.WriteLaunches(line, CodexFixture.Launch(fx.Start.AddHours(1), "new.md"));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("One", Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteLaunches(line);
        fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2", created: fx.Start.AddSeconds(2)));
        IReadOnlyList<CodexRun> cut = runs.Read(fx.Now);

        Assert.Equal("One", CodexFixture.ById(cut, "task-1").Title);
        Assert.Equal(ICodexRuns.UntitledRun, CodexFixture.ById(cut, "task-2").Title);
    }

    [Theory]
    [InlineData("running")]
    [InlineData("completed")]
    public void A_title_once_read_outlives_the_log_it_came_from(string status)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.Job(status: status, pid: status == "running" ? Environment.ProcessId : null));
        fx.WriteLaunches(
            CodexFixture.Launch(fx.Start.AddHours(-1), "old.md"),
            CodexFixture.Launch(fx.Start, "one.md", childPid: Environment.ProcessId));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("One", Assert.Single(runs.Read(fx.Now)).Title);

        File.Move(fx.LaunchLog, fx.LaunchLog + ".moved");
        Assert.Equal("One", Assert.Single(runs.Read(fx.Now)).Title);

        fx.WriteLaunches(CodexFixture.Launch(fx.Start.AddMinutes(1), "two.md"));
        CodexRun run = Assert.Single(runs.Read(fx.Now));
        Assert.Equal("One", run.Title);
        Assert.Equal("gpt-6.3-astra", run.Model);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json at all")]
    [InlineData("{\"ts\":\"2027-01-02T09:30:00.000Z\",\"event\":\"lau")]
    [InlineData("[1,2,3]")]
    [InlineData("null")]
    [InlineData("7")]
    [InlineData("""{"event":"launch"}""")]
    [InlineData("""{"ts":7,"event":"launch","childPid":"x","cwd":{},"args":"task"}""")]
    [InlineData("""{"ts":"yesterday","event":"launch","childPid":1,"cwd":"C:\\Projects\\demo","args":["task"]}""")]
    [InlineData("""{"ts":"2027-01-02T09:30:00.000Z","event":"launch","childPid":1.5,"cwd":null,"args":[1,null,{}]}""")]
    [InlineData("""{"ts":"2027-01-02T09:30:20.000Z","event":"launch","childPid":1,"cwd":"C:\\Projects\\demo","args":["task","--model"]}""")]
    public void A_garbage_line_costs_only_itself(string garbage)
    {
        var fx = CodexFixture.Create();

        Assert.Equal("Fix the login", TitleWith(fx, garbage, CodexFixture.Launch(fx.Start), garbage));
    }

    [Fact]
    public void A_launch_far_from_the_logs_end_is_found()
    {
        var fx = CodexFixture.Create();
        string[] later = Enumerable.Range(20, 400).Select(i => CodexFixture.Launch(fx.Start.AddSeconds(i), "later.md")).ToArray();

        Assert.Equal("Fix the login", TitleWith(fx, later.Prepend(CodexFixture.Launch(fx.Start)).ToArray()));
    }
}
