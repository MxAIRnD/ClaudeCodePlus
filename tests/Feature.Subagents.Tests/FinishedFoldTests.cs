using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>What <see cref="FinishedFold"/> shows of a session, folded and opened.</summary>
public sealed class FinishedFoldTests
{
    private const long Now = 1_798_675_200_000;

    private static AgentEntry Agent(string id, AgentStatus status) =>
        new(id, "Title of " + id, "opus56-high", true, null, null, status, Now - 60_000, status is AgentStatus.Running or AgentStatus.Waiting ? null : Now, Now, 0, null, "", "");

    private static BoardGroup Group(string name, params AgentEntry[] agents)
    {
        var feed = new SessionFeed(name, "engine-" + name, null, "", Now, agents);
        return Assert.Single(BoardView.Build(new[] { feed }, _ => null, Now, 0, TimeZoneInfo.Utc, true).Groups);
    }

    // The drawn lines by agent id, "-" for the line of the finished ones.
    private static IEnumerable<string> Lines(FinishedFold fold, BoardGroup group) => fold.Lines(group).Select(row => row?.Agent.Id ?? "-");

    [Fact]
    public void Finished_agents_are_folded_behind_a_line_until_it_is_toggled()
    {
        var fold = new FinishedFold();
        BoardGroup group = Group("s", Agent("done", AgentStatus.Completed), Agent("runs", AgentStatus.Running), Agent("failed", AgentStatus.Failed), Agent("waits", AgentStatus.Waiting));

        Assert.False(fold.IsOpen("s"));
        Assert.Equal(new[] { "runs", "waits", "-" }, Lines(fold, group));

        fold.Toggle("s");
        Assert.True(fold.IsOpen("s"));
        Assert.Equal(new[] { "runs", "waits", "-", "done", "failed" }, Lines(fold, group));

        fold.Toggle("s");
        Assert.False(fold.IsOpen("s"));
        Assert.Equal(new[] { "runs", "waits", "-" }, Lines(fold, group));
    }

    [Fact]
    public void A_session_with_only_finished_agents_is_that_one_line()
    {
        Assert.Equal(new[] { "-" }, Lines(new FinishedFold(), Group("s", Agent("a1", AgentStatus.Completed), Agent("a2", AgentStatus.Killed))));
    }

    [Fact]
    public void Without_a_finished_agent_there_is_no_line_even_when_opened()
    {
        var fold = new FinishedFold();
        fold.Toggle("s");

        Assert.Equal(new[] { "a1" }, Lines(fold, Group("s", Agent("a1", AgentStatus.Running))));
    }

    [Fact]
    public void An_opened_session_stays_open_while_its_agents_come_and_go()
    {
        var fold = new FinishedFold();
        Assert.Equal(new[] { "a1", "-" }, Lines(fold, Group("s", Agent("a1", AgentStatus.Running), Agent("a2", AgentStatus.Completed))));
        fold.Toggle("s");

        Assert.Equal(new[] { "a3", "-", "a1", "a2" }, Lines(fold, Group("s", Agent("a1", AgentStatus.Completed), Agent("a2", AgentStatus.Completed), Agent("a3", AgentStatus.Running))));
        Assert.Equal(new[] { "a3" }, Lines(fold, Group("s", Agent("a3", AgentStatus.Running))));
        Assert.Equal(new[] { "-", "a3" }, Lines(fold, Group("s", Agent("a3", AgentStatus.Completed))));
    }

    [Fact]
    public void Each_session_opens_on_its_own()
    {
        var fold = new FinishedFold();
        fold.Toggle("one");

        Assert.Equal(new[] { "-", "a1" }, Lines(fold, Group("one", Agent("a1", AgentStatus.Completed))));
        Assert.Equal(new[] { "-" }, Lines(fold, Group("two", Agent("a1", AgentStatus.Completed))));
    }

    [Fact]
    public void A_null_group_throws()
    {
        Assert.Throws<ArgumentNullException>(() => new FinishedFold().Lines(null!));
    }
}
