using System.IO;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="StopRequest"/>: where a request goes, and that it never leaves its folder.</summary>
public sealed class StopRequestTests
{
    [Fact]
    public void A_request_is_named_by_the_agent_under_its_sessions_stop_folder()
    {
        Assert.Equal(@"C:\feeds\stop\local_x\a1", StopRequest.PathFor(@"C:\feeds", "local_x", "a1"));
        Assert.Null(StopRequest.PathFor(null, "local_x", "a1"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData(@"a\b")]
    [InlineData("a/b")]
    [InlineData("C:")]
    [InlineData("a*")]
    [InlineData(@"..\..\x")]
    public void A_name_that_is_not_a_plain_file_name_has_no_path(string? name)
    {
        string root = TestFolder.Create();

        Assert.Null(StopRequest.PathFor(root, name, "a1"));
        Assert.Null(StopRequest.PathFor(root, "local_x", name));
        Assert.False(StopRequest.Write(root, name, "a1"));
        Assert.False(StopRequest.Write(root, "local_x", name));
        Assert.Empty(Directory.GetFileSystemEntries(root));
    }

    [Fact]
    public void Writing_creates_the_empty_file_with_its_folders_and_again_is_fine()
    {
        string root = Path.Combine(TestFolder.Create(), "subagents-feed");
        string path = Path.Combine(root, "stop", "local_x", "a1");

        Assert.True(StopRequest.Write(root, "local_x", "a1"));
        Assert.True(File.Exists(path));
        Assert.Equal(0, new FileInfo(path).Length);
        Assert.True(StopRequest.Write(root, "local_x", "a1"));
        Assert.True(StopRequest.Write(root, "local_x", "a2"));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(root, "stop", "local_x")).Length);
    }

    [Fact]
    public void Writing_with_no_path_or_where_a_file_stands_in_the_way_is_false()
    {
        string root = TestFolder.Create();
        File.WriteAllText(Path.Combine(root, "stop"), "a file, not a folder");

        Assert.False(StopRequest.Write(null, "local_x", "a1"));
        Assert.False(StopRequest.Write(root, "local_x", "a1"));
    }
}
