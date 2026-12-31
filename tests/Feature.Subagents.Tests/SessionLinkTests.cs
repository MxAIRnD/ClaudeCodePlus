using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>
/// Which ids become a link, through <see cref="SessionLink.IsHostSessionId"/> and
/// <see cref="SessionLink.Build"/>. Never calls <see cref="SessionLink.Open"/>: it would open the
/// real Claude app.
/// </summary>
public sealed class SessionLinkTests
{
    [Theory]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("local_8804B5B6-7C1D-4E2F-9A3B-0C1D2E3F4A5B")]
    public void A_desktop_session_id_builds_the_apps_link(string id)
    {
        Assert.True(SessionLink.IsHostSessionId(id));
        Assert.Equal("claude://claude.ai/epitaxy/" + id, SessionLink.Build(id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("local_")]
    [InlineData("8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("remote8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("Local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5")]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5bc")]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b ")]
    [InlineData("local_8804b5b67-c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("local_8804b5b607c1d04e2f09a3b00c1d2e3f4a5b")]
    [InlineData("local_8804b5bg-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("local_????????-7c1d-4e2f-9a3b-0c1d2e3f4a5b")]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5*")]
    [InlineData("local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4&x=")]
    public void Anything_else_builds_no_link(string? id)
    {
        Assert.False(SessionLink.IsHostSessionId(id));
        Assert.Null(SessionLink.Build(id));
    }
}
