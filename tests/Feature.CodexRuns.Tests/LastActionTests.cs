using System;
using System.Linq;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>What a running run did last, from its own log.</summary>
public sealed class LastActionTests
{
    private const string PowerShell = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";

    private static string ActivityOf(CodexFixture fx, string text)
    {
        fx.WriteJobs(fx.RunningJob(log: fx.WriteLog(text)));
        return fx.ReadSingle().Activity;
    }

    [Fact]
    public void The_last_line_of_the_log_is_the_activity_without_its_time()
    {
        var fx = CodexFixture.CreateLive();

        Assert.Equal("Editing 2 files.", ActivityOf(fx, fx.LogLine("Turn started.") + fx.LogLine("Editing 2 files.")));
    }

    [Theory]
    [InlineData("Running command: \"" + PowerShell + "\" -Command \"Get-Content C:\\secret.txt\"", "Running command: powershell.exe")]
    [InlineData("Running command: \"C:\\\\Windows\\\\System32\\\\powershell.exe\" -Command \"dir\"", "Running command: powershell.exe")]
    [InlineData("Running command: \"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoProfile", "Running command: pwsh.exe")]
    [InlineData("Command completed: \"" + PowerShell + "\" -Command \"dir\" (exit 0)", "Command completed: powershell.exe")]
    [InlineData("Command completed: \"" + PowerShell + "\" -Command \"dir (old)\" (exit 1)", "Command completed: powershell.exe")]
    [InlineData("Running command: git status --short", "Running command: git")]
    [InlineData("Command completed: git status --short (exit 0)", "Command completed: git")]
    [InlineData("Running command: C:\\Tools\\rg.exe -n needle C:\\Projects", "Running command: rg.exe")]
    [InlineData("Running command: /usr/bin/bash -lc \"ls /tmp\"", "Running command: bash")]
    [InlineData("Running command: ls", "Running command: ls")]
    public void A_command_is_cut_to_its_programs_file_name(string line, string expected)
    {
        var fx = CodexFixture.CreateLive();

        Assert.Equal(expected, ActivityOf(fx, fx.LogLine("Turn started.") + fx.LogLine(line)));
    }

    [Fact]
    public void Neither_the_title_nor_the_text_of_a_block_is_an_action()
    {
        var fx = CodexFixture.CreateLive();
        string text = fx.LogLine("Turn started.") + fx.LogLine("Editing 2 files.") + fx.LogBlock("Assistant message", "First words.\n\nLast words.");

        Assert.Equal("Editing 2 files.", ActivityOf(fx, text));
    }

    [Fact]
    public void An_action_after_a_block_is_the_last_one()
    {
        var fx = CodexFixture.CreateLive();

        Assert.Equal("Turn completed.", ActivityOf(
            fx, fx.LogLine("Editing 2 files.") + fx.LogBlock("Assistant message", "Words.") + fx.LogLine("Turn completed.")));
    }

    [Fact]
    public void A_long_block_does_not_hide_the_action_before_it()
    {
        var fx = CodexFixture.CreateLive();
        string words = string.Join("\n", Enumerable.Range(1, 1_200).Select(i => $"Line {i} of a long answer, with words enough to fill it."));

        Assert.Equal("Editing 2 files.", ActivityOf(fx, fx.LogLine("Editing 2 files.") + fx.LogBlock("Assistant message", words)));
    }

    [Fact]
    public void A_log_that_grows_gives_the_newer_action_at_the_next_reading()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        fx.WriteJobs(fx.RunningJob(log: log));
        ICodexRuns runs = fx.Reader();
        Assert.Equal("Turn started.", Assert.Single(runs.Read(fx.Now)).Activity);

        fx.Append(log, fx.LogLine("Running command: git status"));
        Assert.Equal("Running command: git", Assert.Single(runs.Read(fx.Now)).Activity);

        fx.Append(log, fx.LogLine("Command completed: git status (exit 0)"));
        Assert.Equal("Command completed: git", Assert.Single(runs.Read(fx.Now)).Activity);
    }

    [Fact]
    public void Windows_line_ends_and_letters_of_other_scripts_are_read_as_well()
    {
        var fx = CodexFixture.CreateLive();

        Assert.Equal("Читаю «план» …", ActivityOf(fx, (fx.LogLine("Turn started.") + fx.LogLine("Читаю «план» …")).Replace("\n", "\r\n", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    public void A_log_without_a_line_gives_no_activity(string text)
    {
        var fx = CodexFixture.CreateLive();

        Assert.Equal(string.Empty, ActivityOf(fx, text));
    }

    [Fact]
    public void A_missing_log_gives_no_activity_until_it_is_there()
    {
        var fx = CodexFixture.CreateLive();
        string log = System.IO.Path.Combine(fx.StateRoot, "demo-0a1b2c3d4e5f6071", "jobs", "task-1.log");
        fx.WriteJobs(fx.RunningJob(log: log), fx.RunningJob("task-2"));
        ICodexRuns runs = fx.Reader();
        Assert.All(runs.Read(fx.Now), r => Assert.Equal(string.Empty, r.Activity));

        fx.WriteLog(fx.LogLine("Turn started."));

        Assert.Equal("Turn started.", CodexFixture.ById(runs.Read(fx.Now), "task-1").Activity);
    }

    [Theory]
    [InlineData("completed")]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public void An_ended_run_has_no_activity(string word)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: word, log: fx.WriteLog(fx.LogLine("Turn completed."))));

        Assert.Equal(string.Empty, fx.ReadSingle().Activity);
    }
}
