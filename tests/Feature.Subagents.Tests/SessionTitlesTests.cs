using System;
using System.IO;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="SessionTitles"/>: finding a session's record, and how long its title is remembered.</summary>
public sealed class SessionTitlesTests
{
    private const string Id = "local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";
    private const string Other = "local_03b846e4-5f76-450e-8dd9-a4dbc37d0883";

    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    // The desktop store's layout: <root>\<account>\<organization>\local_<uuid>.json.
    private static string WriteRecord(string root, string id, string title, DateTime writtenUtc) =>
        WriteText(root, id, $$"""{"sessionId":"{{id}}","title":"{{title}}"}""", writtenUtc);

    private static string WriteText(string root, string id, string text, DateTime writtenUtc)
    {
        string folder = Path.Combine(root, "account", "organization");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, id + ".json");
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, writtenUtc);
        return path;
    }

    [Theory]
    [InlineData("""{"title":"NVIDIA App and SSD wear"}""", "NVIDIA App and SSD wear")]
    [InlineData("""{"a":{"title":"inner"},"title":"  Padded  "}""", "Padded")]
    [InlineData("""{"title":""}""", null)]
    [InlineData("""{"title":"   "}""", null)]
    [InlineData("""{"title":7}""", null)]
    [InlineData("""{"title":null}""", null)]
    [InlineData("""{"a":{"title":"inner"}}""", null)]
    [InlineData("""["title"]""", null)]
    [InlineData("""{"title":"cut""", null)]
    [InlineData("""{"title":"cut \ud83d"}""", null)]
    [InlineData("", null)]
    public void The_title_is_the_root_objects_own_text_trimmed(string json, string? expected)
    {
        Assert.Equal(expected, SessionTitles.ParseTitle(json));
    }

    [Fact]
    public void A_record_two_folders_down_gives_its_title()
    {
        string root = TestFolder.Create();
        WriteRecord(root, Id, "First", Now);
        WriteRecord(root, Other, "Second", Now);
        var titles = new SessionTitles(root);

        Assert.Equal("First", titles.TitleOf(Id, Now));
        Assert.Equal("Second", titles.TitleOf(Other, Now));
    }

    [Fact]
    public void A_title_is_answered_from_memory_for_a_while_and_read_again_after_it()
    {
        string root = TestFolder.Create();
        WriteRecord(root, Id, "Before", Now);
        var titles = new SessionTitles(root);
        Assert.Equal("Before", titles.TitleOf(Id, Now));

        WriteRecord(root, Id, "After", Now + TimeSpan.FromSeconds(1));

        Assert.Equal("Before", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery - TimeSpan.FromMilliseconds(1)));
        Assert.Equal("After", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery));
    }

    [Fact]
    public void A_record_that_appears_later_is_found_at_the_next_look()
    {
        string root = TestFolder.Create();
        var titles = new SessionTitles(root);
        Assert.Null(titles.TitleOf(Id, Now));

        WriteRecord(root, Id, "Late", Now);

        Assert.Null(titles.TitleOf(Id, Now + TimeSpan.FromSeconds(1)));
        Assert.Equal("Late", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery));
    }

    [Fact]
    public void A_record_that_cannot_be_read_at_the_moment_keeps_the_title_read_before()
    {
        string root = TestFolder.Create();
        WriteRecord(root, Id, "Before", Now);
        var titles = new SessionTitles(root);
        titles.TitleOf(Id, Now);
        WriteRecord(root, Id, "After", Now + TimeSpan.FromSeconds(1));

        using (new FileStream(Path.Combine(root, "account", "organization", Id + ".json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal("Before", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery));
        }

        Assert.Equal("After", titles.TitleOf(Id, Now + (2 * SessionTitles.RefreshEvery)));
    }

    [Theory]
    [InlineData("""{"sessionId":"x"}""")]
    [InlineData("""{"title":""}""")]
    [InlineData("""{"title":"cut \ud83d"}""")]
    [InlineData("{")]
    public void A_record_rewritten_without_a_title_keeps_the_title_read_before(string text)
    {
        string root = TestFolder.Create();
        WriteRecord(root, Id, "Before", Now);
        var titles = new SessionTitles(root);
        titles.TitleOf(Id, Now);

        WriteText(root, Id, text, Now + TimeSpan.FromSeconds(1));

        Assert.Equal("Before", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery));
        Assert.Equal("Before", titles.TitleOf(Id, Now + (2 * SessionTitles.RefreshEvery)));
    }

    [Fact]
    public void A_record_moved_away_keeps_the_title_read_before()
    {
        string root = TestFolder.Create();
        string path = WriteRecord(root, Id, "Before", Now);
        var titles = new SessionTitles(root);
        titles.TitleOf(Id, Now);

        File.Move(path, path + ".moved");

        Assert.Equal("Before", titles.TitleOf(Id, Now + SessionTitles.RefreshEvery));
        Assert.Equal("Before", titles.TitleOf(Id, Now + (2 * SessionTitles.RefreshEvery)));
        Assert.Null(new SessionTitles(root).TitleOf(Id, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0d62bd69-e8f3-4a8b-8d39-b6d195acea5f")]
    [InlineData("local_*")]
    public void An_id_that_is_not_a_desktop_session_id_has_no_title(string? id)
    {
        string root = TestFolder.Create();
        WriteRecord(root, Id, "First", Now);

        Assert.Null(new SessionTitles(root).TitleOf(id, Now));
    }

    [Fact]
    public void A_null_or_missing_root_and_a_missing_record_have_no_title()
    {
        string root = TestFolder.Create();
        WriteRecord(root, Other, "Second", Now);

        Assert.Null(new SessionTitles(null).TitleOf(Id, Now));
        Assert.Null(new SessionTitles(Path.Combine(root, "gone")).TitleOf(Id, Now));
        Assert.Null(new SessionTitles(root).TitleOf(Id, Now));
    }

    [Fact]
    public void Null_text_throws()
    {
        Assert.Throws<ArgumentNullException>(() => SessionTitles.ParseTitle(null!));
    }
}
