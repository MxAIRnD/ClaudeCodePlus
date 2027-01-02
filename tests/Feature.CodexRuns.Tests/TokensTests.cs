using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>The tokens of a run's latest request, from Codex's own file of the conversation.</summary>
public sealed class TokensTests
{
    private const int Block = 64 * 1024;
    private const int HalfBlock = Block / 2;

    private const string NoInfo = """{"type":"event_msg","payload":{"type":"token_count","info":null,"rate_limits":{}}}""";

    private static long TokensOf(CodexFixture fx, string text)
    {
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        fx.WriteConversation(text);
        return fx.ReadSingle().Tokens;
    }

    [Fact]
    public void The_latest_requests_count_wins_over_earlier_ones_and_over_the_totals()
    {
        var fx = CodexFixture.Create();

        Assert.Equal(84_200, TokensOf(fx, CodexFixture.Lines(
            CodexFixture.TokenCount(99_000, 99_000), CodexFixture.TokenCount(84_200, 183_200)) + CodexFixture.Filler(200)));
    }

    [Fact]
    public void A_count_larger_than_32_bits_is_read()
    {
        var fx = CodexFixture.Create();

        Assert.Equal(5_000_000_000, TokensOf(fx, CodexFixture.Lines(CodexFixture.TokenCount(5_000_000_000, 6_000_000_000))));
    }

    [Theory]
    [InlineData(NoInfo)]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count"}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","info":{"total_token_usage":{"total_tokens":777}}}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","info":{"last_token_usage":{"input_tokens":777}}}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"token_count","info":{"last_token_usage":{"total_tokens":"777"}}}}""")]
    [InlineData("""{"type":"event_msg","payload":{"type":"agent_message","message":"{\"type\":\"token_count\",\"info\":{\"last_token_usage\":{\"total_tokens\":777}}}"}}""")]
    [InlineData("""{"type":"response_item","payload":{"type":"output","output":{"type":"token_count","info":{"last_token_usage":{"total_tokens":777}}}}}""")]
    [InlineData("""{"type":"token_count","info":{"last_token_usage":{"total_tokens":777}}}""")]
    [InlineData("""["token_count","last_token_usage","total_tokens",777]""")]
    [InlineData("token_count last_token_usage total_tokens 777")]
    [InlineData("")]
    public void A_line_that_tells_no_count_leaves_the_one_before_it(string line)
    {
        var fx = CodexFixture.Create();

        Assert.Equal(84_200, TokensOf(fx, CodexFixture.Lines(CodexFixture.TokenCount(84_200), line)));
    }

    [Fact]
    public void Lines_longer_than_a_block_after_and_before_the_count_are_passed_over()
    {
        var fx = CodexFixture.Create();

        Assert.Equal(84_200, TokensOf(
            fx,
            CodexFixture.Lines(CodexFixture.TokenCount(1_000)) + CodexFixture.Filler(Block + 5) + CodexFixture.Lines(CodexFixture.TokenCount(84_200))
                + CodexFixture.Filler(HalfBlock + 17) + CodexFixture.Filler(Block + 17)));
    }

    // One file, written anew for each place of the boundary and read by a new reader each time.
    [Theory]
    [InlineData(Block, true)]
    [InlineData(HalfBlock, true)]
    [InlineData(Block, false)]
    [InlineData(HalfBlock, false)]
    public void A_count_split_by_a_block_boundary_at_any_place_is_read(int block, bool isCountedFromTheEnd)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        int length = CodexFixture.TokenCount(84_200).Length + 1;
        // The boundary walks through the whole line and past both its ends.
        for (int beside = block - length - 2; beside <= block + 2; beside += 5)
        {
            string count = CodexFixture.Lines(CodexFixture.TokenCount(10_000 + beside));
            fx.WriteConversation(isCountedFromTheEnd ? CodexFixture.Filler(1_000) + count + CodexFixture.Filler(beside) : CodexFixture.Filler(beside) + count);

            Assert.Equal(10_000 + beside, fx.ReadSingle().Tokens);
        }
    }

    [Theory]
    [InlineData(Block)]
    [InlineData(HalfBlock)]
    public void A_letter_of_several_bytes_split_by_a_block_boundary_does_no_harm(int block)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        string letters = string.Concat(Enumerable.Repeat("ж", 120));
        string line = CodexFixture.TokenCount(84_200).Replace("\"timestamp\"", $"\"{letters}\":\"{letters}\",\"timestamp\"", StringComparison.Ordinal);
        int bytes = Encoding.UTF8.GetByteCount(line) + 1;
        for (int after = block - bytes; after < block - bytes + 300; after += 51)
        {
            fx.WriteConversation(CodexFixture.Lines(line) + CodexFixture.Filler(after));

            Assert.Equal(84_200, fx.ReadSingle().Tokens);
        }
    }

    [Fact]
    public void A_conversation_that_grows_gives_the_newer_count_and_keeps_it_over_lines_without_one()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        string file = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(10_000)) + CodexFixture.Filler(HalfBlock + 9));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, CodexFixture.Filler(Block + 5));
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, CodexFixture.Lines(CodexFixture.TokenCount(20_000)) + CodexFixture.Filler(HalfBlock + 5));
        Assert.Equal(20_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, CodexFixture.Lines(CodexFixture.TokenCount(15_000)));
        Assert.Equal(15_000, Assert.Single(runs.Read(fx.Now)).Tokens);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(0, 250)]
    [InlineData(Block + 5, 30)]
    public void An_unfinished_last_line_counts_once_it_is_finished(int before, int written)
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        string line = CodexFixture.TokenCount(20_000);
        string file = fx.WriteConversation(
            CodexFixture.Lines(CodexFixture.TokenCount(10_000)) + (before > 0 ? CodexFixture.Filler(before) : string.Empty) + line[..written]);
        ICodexRuns runs = fx.Reader();
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, line[written..] + "\n");

        Assert.Equal(20_000, Assert.Single(runs.Read(fx.Now)).Tokens);
    }

    [Fact]
    public void A_long_line_written_in_three_parts_leaves_the_count_around_it_right()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        string filler = CodexFixture.Filler(Block + HalfBlock);
        string file = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(10_000)) + filler[..(HalfBlock + 9)]);
        ICodexRuns runs = fx.Reader();
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, filler[(HalfBlock + 9)..(Block + 50)]);
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, filler[(Block + 50)..] + CodexFixture.Lines(CodexFixture.TokenCount(20_000)));
        Assert.Equal(20_000, Assert.Single(runs.Read(fx.Now)).Tokens);
    }

    [Theory]
    [InlineData(@"2027\01\01")]
    [InlineData(@"2026\12\25")]
    [InlineData(@"2027\01\03")]
    public void A_conversation_in_the_folder_of_another_day_is_found(string day)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)), day: day);

        Assert.Equal(84_200, fx.ReadSingle().Tokens);
    }

    [Fact]
    public void Each_run_reads_its_own_conversation()
    {
        const string other = "019b7e00-1111-7222-8333-444455557777";
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1", thread: CodexFixture.Thread), fx.Job("task-2", thread: other), fx.Job("task-3"));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(1_000)));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(2_000)), other);

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal(1_000, CodexFixture.ById(runs, "task-1").Tokens);
        Assert.Equal(2_000, CodexFixture.ById(runs, "task-2").Tokens);
        Assert.Equal(0, CodexFixture.ById(runs, "task-3").Tokens);
    }

    [Fact]
    public void A_packed_conversation_is_not_read()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)), extension: ".jsonl.zst");

        Assert.Equal(0, fx.ReadSingle().Tokens);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("019b7e00-*")]
    [InlineData("019b7e00-1111-7222-8333-44445555666?")]
    [InlineData(@"..\02\rollout-2027-01-02T10-30-00-019b7e00-1111-7222-8333-444455556666")]
    [InlineData("a:b|c<d>\"e\0f")]
    [InlineData("")]
    [InlineData(" ")]
    public void A_thread_id_that_is_no_name_finds_no_conversation(string thread)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: thread));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));

        Assert.Equal(0, fx.ReadSingle().Tokens);
    }

    [Fact]
    public void A_conversation_named_or_written_later_is_found_then()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(fx.RunningJob());
        ICodexRuns runs = fx.Reader();
        Assert.Equal(0, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        Assert.Equal(0, Assert.Single(runs.Read(fx.Now.AddMinutes(1))).Tokens);

        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));
        Assert.Equal(84_200, Assert.Single(runs.Read(fx.Now.AddMinutes(2))).Tokens);
    }

    [Theory]
    [InlineData(-1, 20_000)]
    [InlineData(0, 20_000)]
    [InlineData(1, 10_000)]
    public void The_tokens_of_an_ended_run_are_as_of_its_end(int milliseconds, long expected)
    {
        var fx = CodexFixture.Create();
        DateTime end = fx.Start.AddMinutes(10);

        Assert.Equal(expected, TokensOf(fx, CodexFixture.Lines(
            CodexFixture.TokenCount(10_000, at: fx.Start.AddMinutes(1)), CodexFixture.TokenCount(20_000, at: end.AddMilliseconds(milliseconds)))));
    }

    [Fact]
    public void Two_runs_of_one_conversation_have_each_the_count_of_its_own_end()
    {
        var fx = CodexFixture.CreateLive();
        fx.WriteJobs(
            fx.Job("task-1", created: fx.Start.AddHours(-3), thread: CodexFixture.Thread),
            fx.Job("task-2", created: fx.Start.AddHours(-2), thread: CodexFixture.Thread),
            fx.RunningJob("task-3", thread: CodexFixture.Thread));
        string file = fx.WriteConversation(
            CodexFixture.Lines(CodexFixture.TokenCount(10_000, at: fx.Start.AddHours(-3).AddMinutes(9))) + CodexFixture.Filler(Block + 5)
                + CodexFixture.Lines(CodexFixture.TokenCount(20_000, at: fx.Start.AddHours(-2).AddMinutes(9)), CodexFixture.TokenCount(30_000, at: fx.Start.AddMinutes(1))));
        ICodexRuns runs = fx.Reader();
        IReadOnlyList<CodexRun> first = runs.Read(fx.Now);

        fx.Append(file, CodexFixture.Lines(CodexFixture.TokenCount(40_000, at: fx.Start.AddMinutes(2))));
        IReadOnlyList<CodexRun> second = runs.Read(fx.Now.AddSeconds(1));

        Assert.Equal(new long[] { 10_000, 20_000, 30_000 }, first.OrderBy(r => r.StartedAtMs).Select(r => r.Tokens));
        Assert.Equal(new long[] { 10_000, 20_000, 40_000 }, second.OrderBy(r => r.StartedAtMs).Select(r => r.Tokens));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"timestamp\":null,")]
    [InlineData("\"timestamp\":7,")]
    [InlineData("\"timestamp\":\"yesterday\",")]
    public void A_count_without_a_readable_time_is_an_ended_runs_too(string time)
    {
        var fx = CodexFixture.Create();
        string untimed = """{TIME"type":"event_msg","payload":{"type":"token_count","info":{"last_token_usage":{"total_tokens":20000}}}}""".Replace("TIME", time, StringComparison.Ordinal);

        Assert.Equal(20_000, TokensOf(fx, CodexFixture.Lines(
            CodexFixture.TokenCount(10_000, at: fx.Start.AddMinutes(1)), untimed, CodexFixture.TokenCount(30_000, at: fx.Start.AddHours(1)))));
    }

    [Fact]
    public void A_count_written_right_before_the_end_is_the_ended_runs_and_one_written_after_it_is_not()
    {
        var fx = CodexFixture.CreateLive();
        DateTime end = fx.Start.AddMinutes(10);
        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        string file = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(10_000, at: fx.Start.AddMinutes(1))));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(10_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.Append(file, CodexFixture.Lines(CodexFixture.TokenCount(20_000, at: end.AddSeconds(-1)), CodexFixture.TokenCount(30_000, at: end.AddMinutes(5))));
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread, completed: end));

        Assert.Equal(20_000, Assert.Single(runs.Read(fx.Now.AddSeconds(1))).Tokens);
    }

    [Fact]
    public void A_later_count_read_while_the_record_still_said_running_is_taken_back()
    {
        var fx = CodexFixture.CreateLive();
        DateTime end = fx.Start.AddMinutes(10);
        fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread));
        fx.WriteConversation(CodexFixture.Lines(
            CodexFixture.TokenCount(20_000, at: end.AddSeconds(-1)), CodexFixture.TokenCount(30_000, at: end.AddSeconds(1))));
        ICodexRuns runs = fx.Reader();
        Assert.Equal(30_000, Assert.Single(runs.Read(fx.Now)).Tokens);

        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread, completed: end));

        Assert.Equal(20_000, Assert.Single(runs.Read(fx.Now.AddSeconds(1))).Tokens);
    }

    [Fact]
    public void A_run_whose_process_is_gone_keeps_its_last_count()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(status: "running", thread: CodexFixture.Thread));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200, at: fx.Start.AddMinutes(4))), at: fx.Start.AddMinutes(5));

        CodexRun run = fx.ReadSingle();

        Assert.Equal(CodexRunStatus.Stopped, run.Status);
        Assert.Equal(84_200, run.Tokens);
    }

    [Fact]
    public void An_ended_runs_conversation_held_by_another_is_read_when_it_is_free()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread));
        string file = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));
        ICodexRuns runs = fx.Reader();

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(0, Assert.Single(runs.Read(fx.Now)).Tokens);
        }

        Assert.Equal(84_200, Assert.Single(runs.Read(fx.Now.AddMinutes(1))).Tokens);
    }

    [Fact]
    public void A_conversation_without_a_count_has_no_tokens()
    {
        var fx = CodexFixture.Create();

        Assert.Equal(0, TokensOf(fx, CodexFixture.Lines(NoInfo) + CodexFixture.Filler(Block + 5)));
    }
}
