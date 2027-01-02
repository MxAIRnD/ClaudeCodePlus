using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>What <see cref="BoardView.Build"/> makes of the feeds: which agents are shown, in what order, in what words.</summary>
public sealed class BoardViewTests
{
    private const long Now = 1_798_675_200_000;
    private const long Minute = 60_000;

    // Now is 31 Dec 2026 00:00 UTC, so 02:00 here, two hours ahead with no summer time.
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");

    private static AgentEntry Agent(
        string id, AgentStatus status = AgentStatus.Running, long started = Now - (5 * Minute), long? ended = null, long active = Now,
        string? model = "claude-opus-5-6", string? effort = "high", long tokens = 0, double? cost = null, string activity = "", string result = "") =>
        new(id, "Title of " + id, "opus56-high", true, model, effort, status, started, ended, active, tokens, cost, activity, result);

    private static AgentEntry Done(string id, long ended, AgentStatus status = AgentStatus.Completed) =>
        Agent(id, status, started: ended - Minute, ended: ended, active: ended);

    private static AgentEntry Codex(
        string id, AgentStatus status = AgentStatus.Running, long started = Now - (5 * Minute), long? ended = null, long active = Now) =>
        new(id, "Title of " + id, CodexAgents.AgentType, false, "gpt-6.3-astra", "xhigh", status, started, ended, active, 0, null, string.Empty, string.Empty) { IsCodex = true };

    private static SessionFeed Feed(string name, params AgentEntry[] agents) => FeedAt(name, Now, agents);

    private static SessionFeed FeedAt(string name, long at, params AgentEntry[] agents) =>
        new(name, "engine-" + name, null, @"C:\Projects\" + name, at, agents);

    private static BoardView Build(params SessionFeed[] feeds) => BoardView.Build(feeds, _ => null, Now, 0, Zone, true);

    private static BoardRow OnlyRow(AgentEntry agent) => Assert.Single(Assert.Single(Build(Feed("s", agent)).Groups).Rows);

    private static IEnumerable<string> Ids(BoardGroup group) => group.Rows.Select(r => r.Agent.Id);

    [Fact]
    public void Live_agents_come_first_by_start_then_finished_ones_by_latest_end()
    {
        BoardView view = Build(Feed(
            "s",
            Done("early-end", Now - (3 * Minute)),
            Agent("late-start", started: Now - Minute),
            Done("late-end", Now - Minute),
            Agent("early-start", AgentStatus.Waiting, started: Now - (9 * Minute))));

        Assert.Equal(new[] { "early-start", "late-start", "late-end", "early-end" }, Ids(Assert.Single(view.Groups)));
        Assert.Equal(2, view.Running);
        Assert.Equal(2, view.Finished);
        Assert.Equal("Subagents: 2 running, 2 finished", view.Summary);
        Assert.Equal(Now - Minute, view.NewestStartMs);
    }

    [Fact]
    public void Finished_agents_too_old_or_cleared_are_left_out()
    {
        SessionFeed feed = Feed(
            "s",
            Done("just-kept", Now - BoardView.KeepFinishedMs),
            Done("too-old", Now - BoardView.KeepFinishedMs - 1),
            Done("recent", Now - Minute));

        Assert.Equal(new[] { "recent", "just-kept" }, Ids(Assert.Single(Build(feed).Groups)));

        BoardView cleared = BoardView.Build(new[] { feed }, _ => null, Now, Now - Minute - 1);
        Assert.Equal(new[] { "recent" }, Ids(Assert.Single(cleared.Groups)));
        Assert.Empty(BoardView.Build(new[] { feed }, _ => null, Now, Now - Minute).Groups);
    }

    [Fact]
    public void Clearing_never_hides_a_live_agent()
    {
        BoardView view = BoardView.Build(new[] { Feed("s", Agent("a1"), Done("a2", Now - Minute)) }, _ => null, Now, Now);

        Assert.Equal(new[] { "a1" }, Ids(Assert.Single(view.Groups)));
    }

    [Fact]
    public void A_session_with_nothing_shown_has_no_group_and_its_title_is_not_asked_for()
    {
        var asked = new List<string>();
        BoardView view = BoardView.Build(
            new[] { Feed("empty"), Feed("old", Done("a1", Now - BoardView.KeepFinishedMs - 1)), Feed("shown", Agent("a2")) },
            feed =>
            {
                asked.Add(feed.Name);
                return "Title";
            },
            Now,
            0);

        Assert.Equal("shown", Assert.Single(view.Groups).SessionName);
        Assert.Equal(new[] { "shown" }, asked);
    }

    [Fact]
    public void Nothing_to_show_is_an_empty_view()
    {
        BoardView view = Build();

        Assert.Empty(view.Groups);
        Assert.Equal(0, view.NewestStartMs);
        Assert.Equal("Subagents: 0 running, 0 finished", view.Summary);
        Assert.Equal(BoardView.Empty.Signature, view.Signature);
    }

    [Theory]
    [InlineData("The app's title", @"C:\Projects\ytaudio", "The app's title")]
    [InlineData(null, @"C:\Projects\ytaudio", "ytaudio")]
    [InlineData("  ", @"C:\Projects\ytaudio", "ytaudio")]
    [InlineData(null, "", "local_x")]
    public void The_title_falls_back_to_the_folder_and_then_to_the_feeds_name(string? appTitle, string cwd, string expected)
    {
        var feed = new SessionFeed("local_x", "abc", "local_host", cwd, Now, new[] { Agent("a1") });

        BoardGroup group = Assert.Single(BoardView.Build(new[] { feed }, _ => appTitle, Now, 0).Groups);

        Assert.Equal(expected, group.Title);
        Assert.Equal("local_x", group.SessionName);
        Assert.Equal("local_host", group.HostSessionId);
    }

    [Fact]
    public void A_live_agent_in_a_feed_gone_stale_reads_as_not_responding_and_is_not_counted()
    {
        long at = Now - BoardView.SilentAfterMs - 1;
        BoardView view = Build(FeedAt("s", at, Agent("a1", started: at - (2 * Minute), active: at), Done("a2", at - Minute)));

        BoardGroup group = Assert.Single(view.Groups);
        Assert.True(group.IsSilent);
        // Its clock stands where the feed stopped.
        Assert.Equal("session not responding · Opus 5.6 · high · 2m 00s", group.Rows[0].Facts);
        Assert.True(group.Rows[0].IsAmber);
        Assert.Equal("finished 31 Dec 01:57 · Opus 5.6 · high · 1m 00s", group.Rows[1].Facts);
        Assert.False(group.Rows[1].IsAmber);
        Assert.Equal(0, view.Running);
        Assert.Equal(1, view.Finished);
    }

    [Fact]
    public void A_feed_is_silent_only_past_the_limit_and_with_a_live_agent()
    {
        Assert.False(Assert.Single(Build(FeedAt("s", Now - BoardView.SilentAfterMs, Agent("a1"))).Groups).IsSilent);
        Assert.False(Assert.Single(Build(FeedAt("s", Now - (60 * Minute), Done("a1", Now - (61 * Minute)))).Groups).IsSilent);
    }

    [Fact]
    public void An_agent_that_ran_in_a_session_silent_for_longer_than_a_day_is_left_out()
    {
        long kept = Now - BoardView.KeepFinishedMs;

        Assert.Single(Build(FeedAt("s", kept, Agent("a1", started: kept - Minute, active: kept))).Groups);
        Assert.Empty(Build(FeedAt("s", kept - 1, Agent("a1", started: kept - Minute, active: kept - 1))).Groups);
    }

    [Fact]
    public void A_running_agent_without_movement_reads_as_quiet()
    {
        BoardRow quiet = OnlyRow(Agent("a1", started: Now - (6 * Minute), active: Now - (4 * Minute)));
        BoardRow moving = OnlyRow(Agent("a1", started: Now - (6 * Minute), active: Now - BoardView.QuietAfterMs));

        Assert.Equal("quiet 4m 00s · Opus 5.6 · high · 6m 00s", quiet.Facts);
        Assert.True(quiet.IsAmber);
        Assert.Equal("Opus 5.6 · high · 6m 00s", moving.Facts);
        Assert.False(moving.IsAmber);
    }

    [Fact]
    public void A_run_of_Codex_reads_as_quiet_only_after_ten_minutes()
    {
        BoardRow thinking = OnlyRow(Codex("c1", started: Now - (12 * Minute), active: Now - BoardView.CodexQuietAfterMs));
        BoardRow quiet = OnlyRow(Codex("c1", started: Now - (12 * Minute), active: Now - BoardView.CodexQuietAfterMs - 1));
        BoardRow subagent = OnlyRow(Agent("a1", started: Now - (12 * Minute), active: Now - BoardView.QuietAfterMs - 1));

        Assert.Equal(10 * Minute, BoardView.CodexQuietAfterMs);
        Assert.Equal("GPT-6.3 Astra · xhigh · 12m 00s", thinking.Facts);
        Assert.False(thinking.IsAmber);
        Assert.Equal("quiet 10m 00s · GPT-6.3 Astra · xhigh · 12m 00s", quiet.Facts);
        Assert.True(quiet.IsAmber);
        Assert.Equal("quiet 3m 00s · Opus 5.6 · high · 12m 00s", subagent.Facts);
        Assert.True(subagent.IsAmber);
    }

    [Theory]
    [InlineData(Now - (30 * Minute))]
    [InlineData(Now - BoardView.KeepFinishedMs - Minute)]
    [InlineData(0)]
    public void A_run_of_Codex_in_a_session_whose_feed_is_old_is_running_and_the_session_is_not_silent(long at)
    {
        BoardView view = Build(FeedAt("s", at, Codex("c1"), Done("a1", Now - (40 * Minute))));

        BoardGroup group = Assert.Single(view.Groups);
        Assert.False(group.IsSilent);
        Assert.Equal(new[] { "c1", "a1" }, Ids(group));
        Assert.Equal("GPT-6.3 Astra · xhigh · 5m 00s", group.Rows[0].Facts);
        Assert.False(group.Rows[0].IsAmber);
        Assert.Equal(1, view.Running);
        Assert.Equal(1, view.Finished);
    }

    [Fact]
    public void A_silent_sessions_subagent_does_not_make_its_run_of_Codex_silent()
    {
        long at = Now - (2 * Minute);
        BoardView view = Build(FeedAt("s", at, Agent("a1", started: at - Minute, active: at), Codex("c1")));

        BoardGroup group = Assert.Single(view.Groups);
        Assert.True(group.IsSilent);
        BoardRow run = Assert.Single(group.Rows, r => r.Agent.Id == "c1");
        BoardRow subagent = Assert.Single(group.Rows, r => r.Agent.Id == "a1");
        Assert.Equal("GPT-6.3 Astra · xhigh · 5m 00s", run.Facts);
        Assert.False(run.IsAmber);
        Assert.StartsWith("session not responding · ", subagent.Facts, StringComparison.Ordinal);
        Assert.True(subagent.IsAmber);
        Assert.Equal(1, view.Running);
    }

    [Fact]
    public void A_run_of_Codex_stays_when_the_subagents_of_its_long_silent_session_are_left_out()
    {
        long at = Now - BoardView.KeepFinishedMs - 1;
        BoardView view = Build(FeedAt("s", at, Agent("a1", started: at - Minute, active: at), Codex("c1")));

        Assert.Equal(new[] { "c1" }, Ids(Assert.Single(view.Groups)));
        Assert.Equal(1, view.Running);
        Assert.Equal(Now - (5 * Minute), view.NewestStartMs);
    }

    [Fact]
    public void A_finished_run_of_Codex_is_shown_for_a_day_and_until_it_is_cleared()
    {
        static AgentEntry Ended(string id, long ended, AgentStatus status) => Codex(id, status, ended - Minute, ended, ended);
        SessionFeed feed = FeedAt(
            "s",
            0,
            Ended("just-kept", Now - BoardView.KeepFinishedMs, AgentStatus.Completed),
            Ended("too-old", Now - BoardView.KeepFinishedMs - 1, AgentStatus.Completed),
            Ended("recent", Now - Minute, AgentStatus.Failed),
            Codex("running"));

        BoardView view = Build(feed);
        BoardView cleared = BoardView.Build(new[] { feed }, _ => null, Now, Now, Zone, true);

        Assert.Equal(new[] { "running", "recent", "just-kept" }, Ids(Assert.Single(view.Groups)));
        Assert.Equal("failed 31 Dec 01:59 · GPT-6.3 Astra · xhigh · 1m 00s", view.Groups[0].Rows[1].Facts);
        Assert.False(view.Groups[0].Rows[1].IsAmber);
        Assert.Equal(1, view.Running);
        Assert.Equal(2, view.Finished);
        Assert.Equal(new[] { "running" }, Ids(Assert.Single(cleared.Groups)));
    }

    [Fact]
    public void A_session_with_a_running_run_of_Codex_comes_before_the_finished_ones()
    {
        BoardView view = Build(
            Feed("done", Done("a1", Now - Minute)),
            FeedAt("codex", Now - (30 * Minute), Codex("c1")),
            Feed("live", Agent("a2", started: Now - (2 * Minute))));

        Assert.Equal(new[] { "codex", "live", "done" }, view.Groups.Select(g => g.SessionName));
    }

    [Theory]
    [InlineData(AgentStatus.Waiting, "waiting · Opus 5.6 · high · 1m 00s", true)]
    [InlineData(AgentStatus.Failed, "failed 31 Dec 01:59 · Opus 5.6 · high · 1m 00s", false)]
    [InlineData(AgentStatus.Killed, "stopped 31 Dec 01:59 · Opus 5.6 · high · 1m 00s", false)]
    [InlineData(AgentStatus.Completed, "finished 31 Dec 01:59 · Opus 5.6 · high · 1m 00s", false)]
    public void A_status_that_matters_leads_the_facts(AgentStatus status, string expected, bool isAmber)
    {
        BoardRow row = OnlyRow(status == AgentStatus.Waiting ? Agent("a1", status, started: Now - Minute, active: Now - (30 * Minute)) : Done("a1", Now - Minute, status));

        Assert.Equal(expected, row.Facts);
        Assert.Equal(isAmber, row.IsAmber);
    }

    [Fact]
    public void The_facts_are_model_effort_time_tokens_and_cost_in_that_order()
    {
        BoardRow row = OnlyRow(Agent("a1", started: Now - 252_000, tokens: 84_200, cost: 0.42));

        Assert.Equal("Opus 5.6 \u00B7 high \u00B7 4m 12s \u00B7 84K tokens \u00B7 about $0.42", row.Facts);
    }

    [Theory]
    [InlineData(AgentStatus.Completed, "finished 31 Dec 1:59\u00A0AM · Opus 5.6 · high · 4m 00s")]
    [InlineData(AgentStatus.Failed, "failed 31 Dec 1:59\u00A0AM · Opus 5.6 · high · 4m 00s")]
    [InlineData(AgentStatus.Killed, "stopped 31 Dec 1:59\u00A0AM · Opus 5.6 · high · 4m 00s")]
    public void An_end_the_feed_does_not_know_reads_as_the_last_movement(AgentStatus status, string expected)
    {
        SessionFeed feed = Feed("s", Agent("a1", status, active: Now - Minute));

        BoardView view = BoardView.Build(new[] { feed }, _ => null, Now, 0, Zone, false);

        Assert.Equal(expected, Assert.Single(Assert.Single(view.Groups).Rows).Facts);
    }

    [Fact]
    public void An_end_far_outside_the_calendar_is_still_shown()
    {
        Assert.StartsWith("finished 31 Dec 23:59 · ", OnlyRow(Done("a1", long.MaxValue)).Facts, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_zone_and_a_clock_the_computers_own_are_taken()
    {
        SessionFeed feed = Feed("s", Done("a1", Now - Minute));
        bool is24Hour = BoardText.Is24Hour(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern);

        Assert.Equal(
            BoardView.Build(new[] { feed }, _ => null, Now, 0, TimeZoneInfo.Local, is24Hour).Signature,
            BoardView.Build(new[] { feed }, _ => null, Now, 0).Signature);
    }

    [Fact]
    public void Without_a_model_the_type_stands_and_unknown_figures_are_left_out()
    {
        Assert.Equal("opus56-high · 5m 00s", OnlyRow(Agent("a1", model: null, effort: null)).Facts);
    }

    [Fact]
    public void The_note_is_the_activity_while_live_and_the_result_afterwards()
    {
        Assert.Equal("Reading", OnlyRow(Agent("a1", activity: "Reading", result: "Done.")).Note);
        Assert.Equal("Done.", OnlyRow(Agent("a1", AgentStatus.Completed, ended: Now, activity: "Reading", result: "Done.")).Note);
        Assert.Equal(string.Empty, OnlyRow(Agent("a1")).Note);
    }

    [Fact]
    public void Sessions_with_a_live_agent_come_first_longest_running_on_top_then_the_latest_finish()
    {
        BoardView view = Build(
            Feed("done-early", Done("a1", Now - (9 * Minute))),
            Feed("live-late", Agent("a2", started: Now - Minute)),
            Feed("done-late", Done("a3", Now - (2 * Minute))),
            Feed("live-early", Agent("a4", started: Now - (8 * Minute)), Done("a5", Now - (20 * Minute))));

        Assert.Equal(new[] { "live-early", "live-late", "done-late", "done-early" }, view.Groups.Select(g => g.SessionName));
        Assert.Equal(2, view.Running);
        Assert.Equal(3, view.Finished);
        Assert.Equal(Now - Minute, view.NewestStartMs);
    }

    [Fact]
    public void The_signature_is_equal_for_equal_content_and_differs_with_the_facts()
    {
        BoardView first = Build(Feed("s", Agent("a1", tokens: 84_200)));
        BoardView same = Build(Feed("s", Agent("a1", tokens: 84_300)));
        BoardView other = Build(Feed("s", Agent("a1", tokens: 85_200)));

        Assert.Equal(first.Signature, same.Signature);
        Assert.NotEqual(first.Signature, other.Signature);
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => BoardView.Build(null!, _ => null, Now, 0));
        Assert.Throws<ArgumentNullException>(() => BoardView.Build(Array.Empty<SessionFeed>(), null!, Now, 0));
    }
}
