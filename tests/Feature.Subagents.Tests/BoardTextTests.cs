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
