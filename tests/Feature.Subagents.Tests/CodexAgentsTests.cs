using System;
using System.Collections.Generic;
using System.Linq;
using Feature.CodexRuns;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="CodexAgents.AddTo"/>: which session a run of Codex is put into, and as what.</summary>
public sealed class CodexAgentsTests
{
    private const long Now = 1_798_675_200_000;
    private const long Minute = 60_000;
    private const string Host = "local_8804b5b6-7c1d-4e2f-9a3b-0c1d2e3f4a5b";

    private static CodexRun Run(
        string id, string? session = "engine-1", string folder = @"C:\Projects\demo", CodexRunStatus status = CodexRunStatus.Running, long started = Now - (5 * Minute)) =>
        new(id, session, folder, "Title of " + id, "gpt-6.3-astra", "xhigh", status, started,
            status == CodexRunStatus.Running ? null : Now - Minute, Now - Minute, 84_200, "Editing", "Fixed.");

    private static AgentEntry Agent(string id, long started = Now - (5 * Minute)) =>
        new(id, "Title of " + id, "opus56-high", true, "claude-opus-5-6", "high", AgentStatus.Running, started, null, Now, 0, null, string.Empty, string.Empty);

    private static SessionFeed Feed(string name, string session, string? host, params AgentEntry[] agents) =>
        new(name, session, host, @"C:\Projects\" + name, Now, agents);

    private static IReadOnlyList<SessionFeed> Add(IReadOnlyList<SessionFeed> feeds, params CodexRun[] runs) => CodexAgents.AddTo(feeds, runs, _ => null);

    private static IEnumerable<string> Ids(SessionFeed feed) => feed.Agents.Select(a => a.Id);

    [Fact]
    public void A_run_joins_the_agents_of_the_feed_with_its_session_id()
    {
        SessionFeed[] feeds = { Feed("one", "engine-1", null, Agent("a1")), Feed("two", "engine-2", Host, Agent("a2")) };

        IReadOnlyList<SessionFeed> result = CodexAgents.AddTo(feeds, new[] { Run("c1", "engine-2") }, _ => throw new InvalidOperationException("asked"));

        Assert.Equal(new[] { "one", "two" }, result.Select(f => f.Name));
        Assert.Equal(new[] { "a1" }, Ids(result[0]));
        Assert.Equal(new[] { "a2", "c1" }, Ids(result[1]).Order());
        Assert.Equal(("engine-2", Host, @"C:\Projects\two", Now), (result[1].SessionId, result[1].HostSessionId, result[1].Cwd, result[1].AtMs));
    }

    [Fact]
    public void The_entry_carries_what_the_run_tells_and_is_marked_as_Codex()
    {
        AgentEntry entry = Assert.Single(Assert.Single(Add(Array.Empty<SessionFeed>(), Run("c1"))).Agents);

        Assert.Equal(
            new AgentEntry("c1", "Title of c1", "Codex", false, "gpt-6.3-astra", "xhigh", AgentStatus.Running, Now - (5 * Minute), null, Now - Minute, 84_200, null, "Editing", "Fixed.") { IsCodex = true },
            entry);
        Assert.False(Agent("a1").IsCodex);
    }

    [Theory]
    [InlineData(CodexRunStatus.Running, AgentStatus.Running)]
    [InlineData(CodexRunStatus.Completed, AgentStatus.Completed)]
    [InlineData(CodexRunStatus.Failed, AgentStatus.Failed)]
    [InlineData(CodexRunStatus.Stopped, AgentStatus.Killed)]
    public void Each_status_of_a_run_has_its_agent_status(CodexRunStatus status, AgentStatus expected)
    {
        AgentEntry entry = Assert.Single(Assert.Single(Add(Array.Empty<SessionFeed>(), Run("c1", status: status))).Agents);

        Assert.Equal(expected, entry.Status);
        Assert.Equal(status == CodexRunStatus.Running ? null : Now - Minute, entry.EndedAtMs);
    }

    [Fact]
    public void A_run_that_names_no_model_reads_as_Codex()
    {
        BoardView view = BoardView.Build(Add(Array.Empty<SessionFeed>(), Run("c1") with { Model = null, Effort = null, Tokens = 0 }), _ => null, Now, 0);

        Assert.Equal("Codex · 5m 00s", Assert.Single(Assert.Single(view.Groups).Rows).Facts);
    }

    [Fact]
    public void Runs_and_subagents_of_one_session_stand_by_their_start()
    {
        SessionFeed feed = Feed("one", "engine-1", null, Agent("a-early", Now - (9 * Minute)), Agent("a-late", Now - (2 * Minute)));

        SessionFeed result = Assert.Single(Add(new[] { feed }, Run("c-last", started: Now - Minute), Run("c-middle", started: Now - (4 * Minute))));

        Assert.Equal(new[] { "a-early", "c-middle", "a-late", "c-last" }, Ids(result));
    }

    [Fact]
    public void A_session_known_by_another_engine_id_is_found_by_its_desktop_id()
    {
        SessionFeed feed = Feed(Host, "engine-new", Host, Agent("a1"));

        SessionFeed result = Assert.Single(CodexAgents.AddTo(new[] { feed }, new[] { Run("c1", "engine-old") }, id => id == "engine-old" ? Host : null));

        Assert.Equal(new[] { "a1", "c1" }, Ids(result).Order());
        Assert.Equal("engine-new", result.SessionId);
    }

    [Fact]
    public void A_session_without_a_feed_gets_one_named_by_its_desktop_id()
    {
        IReadOnlyList<SessionFeed> result = CodexAgents.AddTo(
            new[] { Feed("other", "engine-9", null, Agent("a1")) }, new[] { Run("c1"), Run("c2") }, _ => Host);

        Assert.Equal(new[] { "a1" }, Ids(Assert.Single(result, f => f.Name == "other")));
        SessionFeed added = Assert.Single(result, f => f.Name == Host);
        Assert.Equal(new[] { "c1", "c2" }, Ids(added).Order());
        Assert.Equal(Host, added.HostSessionId);
        Assert.Equal("engine-1", added.SessionId);
        Assert.Equal(@"C:\Projects\demo", added.Cwd);
        Assert.Equal(0, added.AtMs);
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void A_session_the_desktop_app_does_not_know_gets_a_feed_named_by_its_engine_id()
    {
        SessionFeed added = Assert.Single(Add(Array.Empty<SessionFeed>(), Run("c1")));

        Assert.Equal("engine-1", added.Name);
        Assert.Equal("engine-1", added.SessionId);
        Assert.Null(added.HostSessionId);
    }

    [Fact]
    public void Two_engine_ids_of_one_desktop_session_without_a_feed_share_one()
    {
        IReadOnlyList<SessionFeed> result = CodexAgents.AddTo(Array.Empty<SessionFeed>(), new[] { Run("c1", "engine-old"), Run("c2", "engine-new") }, _ => Host);

        SessionFeed added = Assert.Single(result);
        Assert.Equal(Host, added.Name);
        Assert.Equal(new[] { "c1", "c2" }, Ids(added).Order());
    }

    [Fact]
    public void Runs_without_a_session_id_are_put_together_by_their_folder()
    {
        IReadOnlyList<SessionFeed> result = CodexAgents.AddTo(
            Array.Empty<SessionFeed>(),
            new[] { Run("c1", null), Run("c2", null, @"C:\Projects\other"), Run("c3", null) },
            _ => throw new InvalidOperationException("asked"));

        Assert.Equal(new[] { @"C:\Projects\demo", @"C:\Projects\other" }, result.Select(f => f.Name).Order(StringComparer.Ordinal));
        SessionFeed demo = Assert.Single(result, f => f.Name == @"C:\Projects\demo");
        Assert.Equal(new[] { "c1", "c3" }, Ids(demo).Order());
        Assert.Null(demo.HostSessionId);
        Assert.Equal(@"C:\Projects\demo", demo.Cwd);
        Assert.Equal(0, demo.AtMs);
    }

    [Fact]
    public void Folders_that_differ_only_in_case_are_one_group()
    {
        SessionFeed added = Assert.Single(Add(Array.Empty<SessionFeed>(), Run("c1", null), Run("c2", null, @"c:\projects\DEMO")));

        Assert.Equal(@"C:\Projects\demo", added.Name, ignoreCase: true);
        Assert.Equal(new[] { "c1", "c2" }, Ids(added).Order());
    }

    [Fact]
    public void Runs_with_neither_a_session_id_nor_a_folder_are_one_group_named_Codex()
    {
        IReadOnlyList<SessionFeed> result = Add(
            Array.Empty<SessionFeed>(), Run("c1", null, string.Empty), Run("c2", null), Run("c3", null, string.Empty));

        Assert.Equal(2, result.Count);
        SessionFeed nameless = Assert.Single(result, f => f.Name == "Codex");
        Assert.Equal(new[] { "c1", "c3" }, Ids(nameless).Order());
        Assert.Equal("Codex", Assert.Single(BoardView.Build(new[] { nameless }, _ => null, Now, 0).Groups).Title);
    }

    [Fact]
    public void The_feeds_given_are_not_changed()
    {
        var agents = new List<AgentEntry> { Agent("a1") };
        var feeds = new List<SessionFeed> { new("one", "engine-1", null, @"C:\Projects\one", Now, agents) };

        Assert.Equal(2, CodexAgents.AddTo(feeds, new[] { Run("c1"), Run("c2", "engine-2") }, _ => null).Count);

        Assert.Equal("a1", Assert.Single(agents).Id);
        Assert.Same(agents, Assert.Single(feeds).Agents);
    }

    [Fact]
    public void Without_runs_the_feeds_stay_as_they_are()
    {
        SessionFeed[] feeds = { Feed("one", "engine-1", null, Agent("a1")), Feed("two", "engine-2", Host) };

        Assert.Equal(new[] { "one:a1", "two:" }, Add(feeds).Select(f => f.Name + ":" + string.Concat(Ids(f))));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => CodexAgents.AddTo(null!, Array.Empty<CodexRun>(), _ => null));
        Assert.Throws<ArgumentNullException>(() => CodexAgents.AddTo(Array.Empty<SessionFeed>(), null!, _ => null));
        Assert.Throws<ArgumentNullException>(() => CodexAgents.AddTo(Array.Empty<SessionFeed>(), Array.Empty<CodexRun>(), null!));
    }
}
