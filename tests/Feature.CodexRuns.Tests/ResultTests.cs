using System;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>The one line an ended run leaves, and the private words that never leave a run that did not end.</summary>
public sealed class ResultTests
{
    private const string Prompt = "My private words to Codex";

    private static string ResultOf(CodexFixture fx, string status, string? summary, string? error = null)
    {
        fx.WriteJobs(fx.Job(status: status, summary: summary, error: error));
        return fx.ReadSingle().Result;
    }

    [Theory]
    [InlineData("Fixed the login.", "Fixed the login.")]
    [InlineData("Fixed the login.\nTwo files changed.", "Fixed the login.")]
    [InlineData("Fixed the login.\r\nTwo files changed.", "Fixed the login.")]
    [InlineData("\n\n  Fixed the login.  \nTwo files changed.", "Fixed the login.")]
    [InlineData("# Fixed the login", "Fixed the login")]
    [InlineData("### Fixed the login\n\nTwo files changed.", "Fixed the login")]
    [InlineData("C# is fine", "C# is fine")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void The_result_is_the_first_line_of_the_answer_without_heading_marks(string? summary, string expected)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(expected, ResultOf(fx, "completed", summary));
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("cancelled")]
    public void An_error_goes_before_the_summary(string status)
    {
        var fx = CodexFixture.Create();

        Assert.Equal("Usage limit reached.", ResultOf(fx, status, Prompt, "Usage limit reached.\n   at Made.Up()"));
        Assert.DoesNotContain(Prompt, fx.ReadSingle().ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_cancelled_run_without_an_error_has_no_result(string? error)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(string.Empty, ResultOf(fx, "cancelled", Prompt, error));
        Assert.DoesNotContain(Prompt, fx.ReadSingle().ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_run_without_an_error_gives_the_first_line_of_its_answer()
    {
        var fx = CodexFixture.Create();

        Assert.Equal("I could not finish.", ResultOf(fx, "failed", "I could not finish."));
    }

    [Theory]
    [InlineData(299, 299)]
    [InlineData(300, 300)]
    [InlineData(301, 300)]
    [InlineData(20_000, 300)]
    public void A_long_line_is_cut_to_300_characters(int length, int expected)
    {
        var fx = CodexFixture.Create();
        string line = new('x', length);

        Assert.Equal(new string('x', expected), ResultOf(fx, "completed", line + "\nSecond line."));
        Assert.Equal(new string('x', expected), ResultOf(fx, "failed", null, line));
    }

    [Theory]
    [InlineData(298, 300)]
    [InlineData(299, 299)]
    [InlineData(300, 300)]
    public void The_cut_leaves_no_half_of_an_emoji(int before, int expected)
    {
        var fx = CodexFixture.Create();
        string line = new string('x', before) + "\U0001F600 and more";

        Assert.Equal(line[..expected], ResultOf(fx, "completed", line));
    }

    // The plugin cuts a text by UTF-16 units, so its file can hold half an emoji.
    [Fact]
    public void Half_an_emoji_in_the_files_costs_no_run()
    {
        var fx = CodexFixture.Create();
        fx.WriteState(CodexFixture.State(fx.Job("task-1", summary: "Fixed HALF"), fx.Job("task-2", "failed", error: "Failed HALF")).Replace("HALF", @"\ud83d", StringComparison.Ordinal));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, text: "HALF").Replace("HALF", @"\ud83d", StringComparison.Ordinal));

        Assert.Equal(2, fx.Reader().Read(fx.Now).Count);
    }

    [Fact]
    public void Nothing_of_the_prompt_is_told_while_a_run_runs()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        fx.WriteJobs(fx.RunningJob(log: log, thread: CodexFixture.Thread, summary: Prompt));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, prompt: null, childPid: Environment.ProcessId, text: Prompt));
        fx.WriteConversation("""{"type":"response_item","payload":{"type":"message","role":"user","text":"My private words to Codex"}}""" + "\n" + CodexFixture.TokenCount(84_200) + "\n");

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Running, run.Status);
        Assert.Equal(84_200, run.Tokens);
        Assert.Equal(string.Empty, run.Result);
        Assert.DoesNotContain("private", run.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_of_the_prompt_is_told_of_a_run_whose_process_is_gone()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: "running", summary: Prompt));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Stopped, run.Status);
        Assert.Equal(string.Empty, run.Result);
        Assert.DoesNotContain("private", run.ToString(), StringComparison.Ordinal);
    }
}
