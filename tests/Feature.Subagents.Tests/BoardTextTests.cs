using System;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Every word and figure <see cref="BoardText"/> makes.</summary>
public sealed class BoardTextTests
{
    [Theory]
    [InlineData("claude-opus-5-6", "Opus 5.6")]
    [InlineData("claude-haiku-5-5-20261001[1m]", "Haiku 5.5")]
    [InlineData("us.anthropic.claude-sonnet-5-6", "Sonnet 5.6")]
    [InlineData("claude-opus-5", "Opus 5")]
    [InlineData("claude-fable-5-2[1m]", "Fable 5.2")]
    [InlineData("  claude-opus-5-6  ", "Opus 5.6")]
    [InlineData("claude-3-5-sonnet-20241022", "Sonnet 3.5")]
    [InlineData("claude-3-opus-20240229", "Opus 3")]
    [InlineData("claude-3-5", "claude-3-5")]
    [InlineData("20241022", "20241022")]
    [InlineData("opus", "Opus")]
    [InlineData("gemini-3-pro", "Gemini 3")]
    [InlineData("claude-", "claude-")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void A_model_id_reads_as_its_family_and_version(string? id, string expected)
    {
        Assert.Equal(expected, BoardText.ModelName(id));
    }

    [Theory]
    [InlineData("gpt-6.3-astra", "GPT-6.3 Astra")]
    [InlineData("gpt-5.5", "GPT-5.5")]
    [InlineData("gpt-5", "GPT-5")]
    [InlineData("gpt-5-mini", "GPT-5 Mini")]
    [InlineData("gpt-5.5-codex-max", "GPT-5.5 Codex Max")]
    public void An_OpenAI_model_id_keeps_its_order(string id, string expected)
    {
        Assert.Equal(expected, BoardText.ModelName(id));
    }

    [Theory]
    [InlineData(-5_000, "0s")]
    [InlineData(0, "0s")]
    [InlineData(999, "0s")]
    [InlineData(45_000, "45s")]
    [InlineData(59_999, "59s")]
    [InlineData(60_000, "1m 00s")]
    [InlineData(252_000, "4m 12s")]
    [InlineData(3_599_999, "59m 59s")]
    [InlineData(3_600_000, "1h 00m")]
    [InlineData(3_900_000, "1h 05m")]
    [InlineData(90_000_000, "25h 00m")]
    public void A_duration_reads_in_its_two_largest_units(long milliseconds, string expected)
    {
        Assert.Equal(expected, BoardText.Elapsed(milliseconds));
    }

    [Theory]
    [InlineData(-5, "0")]
    [InlineData(0, "0")]
    [InlineData(840, "840")]
    [InlineData(999, "999")]
    [InlineData(1_000, "1K")]
    [InlineData(1_499, "1K")]
    [InlineData(1_500, "2K")]
    [InlineData(2_500, "3K")]
    [InlineData(84_200, "84K")]
    [InlineData(999_499, "999K")]
    [InlineData(999_600, "1.0M")]
    [InlineData(1_000_000, "1.0M")]
    [InlineData(1_250_000, "1.3M")]
    [InlineData(12_340_000, "12.3M")]
    public void Token_counts_read_as_plain_K_and_M(long n, string expected)
    {
        Assert.Equal(expected, BoardText.Tokens(n));
    }

    [Theory]
    [InlineData(0.42, "about $0.42")]
    [InlineData(0, "about $0.00")]
    [InlineData(-1, "about $0.00")]
    [InlineData(1234.5, "about $1234.50")]
    public void A_cost_reads_as_an_estimate_in_dollars(double usd, string expected)
    {
        Assert.Equal(expected, BoardText.Cost(usd));
    }

    [Theory]
    [InlineData(1, 0, "1 finished")]
    [InlineData(3, 0, "3 finished")]
    [InlineData(3, 1, "3 finished (1\u00A0failed)")]
    [InlineData(1200, 2, "1200 finished (2\u00A0failed)")]
    public void The_finished_line_counts_all_and_names_the_failed_ones(int finished, int failed, string expected)
    {
        Assert.Equal(expected, BoardText.FinishedCount(finished, failed));
    }

    [Theory]
    [InlineData(1_798_727_520_000, 0, true, "31 Dec 14:32")]
    [InlineData(1_798_727_520_000, 0, false, "31 Dec 2:32\u00A0PM")]
    [InlineData(1_798_727_520_000, 600, true, "1 Jan 00:32")]
    [InlineData(1_798_727_520_000, 600, false, "1 Jan 12:32\u00A0AM")]
    [InlineData(1_798_727_520_000, -330, true, "31 Dec 09:02")]
    [InlineData(long.MinValue, 0, true, "1 Jan 00:00")]
    [InlineData(long.MaxValue, 0, true, "31 Dec 23:59")]
    [InlineData(long.MinValue, -60, true, "1 Jan 00:00")]
    [InlineData(long.MaxValue, 60, true, "31 Dec 23:59")]
    public void A_moment_reads_as_its_date_and_time_in_the_zone(long unixMs, int offsetMinutes, bool is24Hour, string expected)
    {
        TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromMinutes(offsetMinutes), "test", "test");

        Assert.Equal(expected, BoardText.DateAndTime(unixMs, zone, is24Hour));
    }

    [Theory]
    [InlineData("HH:mm", true)]
    [InlineData("H:mm", true)]
    [InlineData("h:mm tt", false)]
    [InlineData("hh:mm tt", false)]
    public void The_clock_is_told_by_the_hour_letter_of_the_pattern(string pattern, bool expected)
    {
        Assert.Equal(expected, BoardText.Is24Hour(pattern));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => BoardText.DateAndTime(0, null!, true));
        Assert.Throws<ArgumentNullException>(() => BoardText.Is24Hour(null!));
    }

    [Theory]
    [InlineData(@"C:\Projects\ytaudio", "ytaudio")]
    [InlineData(@"C:\Projects\ytaudio\", "ytaudio")]
    [InlineData("C:/Projects/ytaudio/", "ytaudio")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData("ytaudio", "ytaudio")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void A_path_reads_as_its_last_folder(string? path, string expected)
    {
        Assert.Equal(expected, BoardText.FolderName(path));
    }
}
