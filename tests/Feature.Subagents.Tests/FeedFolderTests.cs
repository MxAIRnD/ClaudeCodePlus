using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="FeedFolder"/>: which files it reads, and when it reads one again.</summary>
public sealed class FeedFolderTests
{
    private static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);

    private static string Feed(string sessionId) => $$"""{"sessionId":"{{sessionId}}","agents":[]}""";

    private static string Write(string folder, string name, string text, DateTime writtenUtc)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, writtenUtc);
        return path;
    }

    [Fact]
    public void Every_json_file_directly_under_the_root_is_read_and_nothing_below_it()
    {
        string root = TestFolder.Create();
        Write(root, "s1.json", Feed("one"), Now);
        Write(root, "s2.json", Feed("two"), Now);
        Write(root, "notes.txt", Feed("three"), Now);
        Write(root, "broken.json", "{", Now);
        Write(Path.Combine(root, "stop"), "s4.json", Feed("four"), Now);
        Write(Path.Combine(root, "stop", "s1"), "a1.json", Feed("five"), Now);

        IReadOnlyList<SessionFeed> feeds = new FeedFolder(root).Read(Now);

        Assert.Equal(new[] { "s1:one", "s2:two" }, feeds.Select(f => f.Name + ":" + f.SessionId).Order());
    }

    [Fact]
    public void A_null_or_missing_root_reads_as_empty()
    {
        Assert.Empty(new FeedFolder(null).Read(Now));
        Assert.Empty(new FeedFolder(Path.Combine(TestFolder.Create(), "gone")).Read(Now));
    }

    [Fact]
    public void A_file_not_written_for_longer_than_the_maximum_age_is_left_out()
    {
        string root = TestFolder.Create();
        Write(root, "kept.json", Feed("kept"), Now - FeedFolder.MaxAge);
        Write(root, "old.json", Feed("old"), Now - FeedFolder.MaxAge - TimeSpan.FromSeconds(1));
        var folder = new FeedFolder(root);

        Assert.Equal("kept", Assert.Single(folder.Read(Now)).SessionId);
        Assert.Empty(folder.Read(Now + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void An_unchanged_file_is_not_parsed_again_and_still_returned()
    {
        string root = TestFolder.Create();
        Write(root, "s1.json", Feed("one"), Now);
        var folder = new FeedFolder(root);
        SessionFeed first = Assert.Single(folder.Read(Now));

        // Same size and write time, other content: only a file read again could tell.
        Write(root, "s1.json", Feed("two"), Now);

        Assert.Same(first, Assert.Single(folder.Read(Now)));
    }

    [Fact]
    public void A_file_changed_in_size_or_in_write_time_is_read_again()
    {
        string root = TestFolder.Create();
        Write(root, "s1.json", Feed("one"), Now);
        var folder = new FeedFolder(root);
        Assert.Equal("one", Assert.Single(folder.Read(Now)).SessionId);

        Write(root, "s1.json", Feed("two"), Now + TimeSpan.FromSeconds(1));
        Assert.Equal("two", Assert.Single(folder.Read(Now)).SessionId);

        Write(root, "s1.json", Feed("three"), Now + TimeSpan.FromSeconds(1));
        Assert.Equal("three", Assert.Single(folder.Read(Now)).SessionId);
    }

    [Fact]
    public void A_file_malformed_after_a_good_read_keeps_that_reading_until_it_is_good_again()
    {
        string root = TestFolder.Create();
        Write(root, "s1.json", Feed("one"), Now);
        var folder = new FeedFolder(root);
        folder.Read(Now);

        Write(root, "s1.json", "{\"sessionId\":", Now + TimeSpan.FromSeconds(1));
        Assert.Equal("one", Assert.Single(folder.Read(Now)).SessionId);
        Assert.Equal("one", Assert.Single(folder.Read(Now)).SessionId);

        Write(root, "s1.json", Feed("two"), Now + TimeSpan.FromSeconds(2));
        Assert.Equal("two", Assert.Single(folder.Read(Now)).SessionId);
    }

    [Fact]
    public void A_file_locked_after_a_good_read_keeps_that_reading_and_is_tried_again()
    {
        string root = TestFolder.Create();
        string path = Write(root, "s1.json", Feed("one"), Now);
        var folder = new FeedFolder(root);
        folder.Read(Now);
        Write(root, "s1.json", Feed("two"), Now + TimeSpan.FromSeconds(1));

        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal("one", Assert.Single(folder.Read(Now)).SessionId);
        }

        Assert.Equal("two", Assert.Single(folder.Read(Now)).SessionId);
    }
}
