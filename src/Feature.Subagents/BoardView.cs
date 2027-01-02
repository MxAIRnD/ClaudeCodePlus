using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Feature.Subagents;

/// <summary>One subagent as the window draws it.</summary>
/// <param name="Agent">The agent, as its session's feed has it.</param>
/// <param name="Facts">The line under the title: a status word when it matters (for an ended agent always, with the date and time of its end), then model, effort, time, tokens and cost, joined by " · ".</param>
/// <param name="Note">The third line: what it is doing while it runs, the first line of its answer once it ended; empty when there is none.</param>
/// <param name="IsAmber">Whether it wants a look: it waits, it has been quiet for <see cref="BoardView.QuietAfterMs"/> (a run of Codex for <see cref="BoardView.CodexQuietAfterMs"/>), or its session stopped answering.</param>
public sealed record BoardRow(AgentEntry Agent, string Facts, string Note, bool IsAmber);

/// <summary>One session's subagents as the window draws them.</summary>
/// <param name="SessionName">The feed's name (<see cref="SessionFeed.Name"/>): where a stop request goes.</param>
/// <param name="HostSessionId">The desktop app's id of the session, for the link that opens it; null when it has none.</param>
/// <param name="Title">The session's title in the app; its folder's name when the app has none; the feed's name as the last resort.</param>
/// <param name="IsSilent">Whether the session has agents that ran when its feed was last written, and the feed has not been written for <see cref="BoardView.SilentAfterMs"/>: the session is gone or hangs. Runs of Codex do not count here: they are in no feed.</param>
/// <param name="Rows">Running agents first, the longest-running on top; then finished ones, the latest on top.</param>
public sealed record BoardGroup(string SessionName, string? HostSessionId, string Title, bool IsSilent, IReadOnlyList<BoardRow> Rows);

/// <summary>Everything the subagents window draws: the sessions that have something to show, and the counts.</summary>
/// <param name="Groups">Sessions with a running agent first, the longest-running on top; then the others, the latest finish on top.</param>
/// <param name="Running">Agents that run or wait, in sessions that still answer, and the runs of Codex that run.</param>
/// <param name="Finished">Agents that ended and are shown.</param>
/// <param name="NewestStartMs">The latest start among the shown agents, Unix milliseconds; 0 with nothing shown.</param>
public sealed record BoardView(IReadOnlyList<BoardGroup> Groups, int Running, int Finished, long NewestStartMs)
{
    /// <summary>A feed not written for this long, with agents that ran, means its session is gone or hangs. The mod writes at least every 15 seconds while an agent runs.</summary>
    public const long SilentAfterMs = 60_000;

    /// <summary>A running agent whose figures did not move for this long is marked quiet.</summary>
    public const long QuietAfterMs = 180_000;

    /// <summary>The same for a run of Codex: it thinks for minutes without a word, over three of them in every second run.</summary>
    public const long CodexQuietAfterMs = 600_000;

    /// <summary>A finished agent is shown for this long after its end.</summary>
    public const long KeepFinishedMs = 24L * 60 * 60 * 1000;

    private string? _signature;

    /// <summary>Nothing to show.</summary>
    public static BoardView Empty { get; } = new(Array.Empty<BoardGroup>(), 0, 0, 0);

    /// <summary>The window's title: <c>Subagents: 2 running, 5 finished</c>.</summary>
    public string Summary => string.Create(CultureInfo.InvariantCulture, $"Subagents: {Running} running, {Finished} finished");

    /// <summary>Every drawn word in one string: two views with the same signature draw the same.</summary>
    public string Signature => _signature ??= BuildSignature();

    /// <summary>
    /// Builds the view from the sessions' feeds as of <paramref name="nowMs"/> (Unix
    /// milliseconds). Shown: every agent that runs or waits, and every finished one that ended
    /// after <paramref name="clearedAtMs"/> ("Clear finished") and within
    /// <see cref="KeepFinishedMs"/>. An agent that ran in a session silent for longer than
    /// <see cref="KeepFinishedMs"/> is left out too. A run of Codex (<see cref="AgentEntry.IsCodex"/>)
    /// is shown as it is told, whether its session's feed is silent or not. A session with nothing shown has no group,
    /// and <paramref name="titleOf"/> (the app's title of a session, or null) is asked for the
    /// others only. A finished agent's end is told in <paramref name="zone"/> and on a 24-hour
    /// or 12-hour clock; null for either takes this computer's own. Pure but for that call and
    /// those two. Throws <see cref="ArgumentNullException"/> for another null argument.
    /// </summary>
    public static BoardView Build(
        IReadOnlyList<SessionFeed> feeds, Func<SessionFeed, string?> titleOf, long nowMs, long clearedAtMs,
        TimeZoneInfo? zone = null, bool? is24Hour = null)
    {
        ArgumentNullException.ThrowIfNull(feeds);
        ArgumentNullException.ThrowIfNull(titleOf);

        TimeZoneInfo endZone = zone ?? TimeZoneInfo.Local;
        bool isEnd24Hour = is24Hour ?? BoardText.Is24Hour(CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern);
        var groups = new List<(BoardGroup Group, long FirstLiveStart, long LastEnd)>();
        int running = 0;
        int finished = 0;
        long newestStart = 0;
        foreach (SessionFeed feed in feeds)
        {
            long silentFor = nowMs - feed.AtMs;
            bool isSilent = silentFor > SilentAfterMs && feed.Agents.Any(a => a.IsLive && !a.IsCodex);
            List<AgentEntry> live = feed.Agents
                .Where(a => a.IsLive && (a.IsCodex || !isSilent || silentFor <= KeepFinishedMs))
                .OrderBy(a => a.StartedAtMs)
                .ToList();
            List<AgentEntry> done = feed.Agents
                .Where(a => !a.IsLive && EndOf(a) > clearedAtMs && nowMs - EndOf(a) <= KeepFinishedMs)
                .OrderByDescending(EndOf)
                .ToList();
            if (live.Count == 0 && done.Count == 0)
            {
                continue;
            }

            var rows = new List<BoardRow>(live.Count + done.Count);
            rows.AddRange(live.Select(a => Row(a, isSilent && !a.IsCodex, isSilent && !a.IsCodex ? feed.AtMs : nowMs, nowMs, string.Empty)));
            rows.AddRange(done.Select(a => Row(a, false, nowMs, nowMs, BoardText.DateAndTime(EndOf(a), endZone, isEnd24Hour))));

            string? title = titleOf(feed);
            if (string.IsNullOrWhiteSpace(title))
            {
                title = BoardText.FolderName(feed.Cwd);
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                title = feed.Name;
            }

            groups.Add((
                new BoardGroup(feed.Name, feed.HostSessionId, title, isSilent, rows),
                live.Count > 0 ? live[0].StartedAtMs : long.MaxValue,
                done.Count > 0 ? EndOf(done[0]) : 0));
            running += live.Count(a => a.IsCodex || !isSilent);
            finished += done.Count;
            newestStart = Math.Max(newestStart, rows.Max(r => r.Agent.StartedAtMs));
        }

        List<BoardGroup> ordered = groups
            .OrderBy(g => g.FirstLiveStart)
            .ThenByDescending(g => g.LastEnd)
            .Select(g => g.Group)
            .ToList();
        return new BoardView(ordered, running, finished, newestStart);
    }

    private static long EndOf(AgentEntry agent) => agent.EndedAtMs ?? agent.ActiveAtMs;

    private static BoardRow Row(AgentEntry agent, bool isSilent, long clockMs, long nowMs, string endedAt)
    {
        bool isQuiet = agent.IsLive && !isSilent && agent.Status == AgentStatus.Running
            && nowMs - agent.ActiveAtMs > (agent.IsCodex ? CodexQuietAfterMs : QuietAfterMs);
        var facts = new List<string>(6);
        if (agent.IsLive && isSilent)
        {
            facts.Add("session not responding");
        }
        else if (agent.Status == AgentStatus.Waiting)
        {
            facts.Add("waiting");
        }
        else if (isQuiet)
        {
            facts.Add("quiet " + BoardText.Elapsed(nowMs - agent.ActiveAtMs));
        }
        else if (agent.Status == AgentStatus.Failed)
        {
            facts.Add("failed " + endedAt);
        }
        else if (agent.Status == AgentStatus.Killed)
        {
            facts.Add("stopped " + endedAt);
        }
        else if (!agent.IsLive)
        {
            facts.Add("finished " + endedAt);
        }

        string model = BoardText.ModelName(agent.Model);
        facts.Add(model.Length > 0 ? model : agent.Type);
        if (!string.IsNullOrEmpty(agent.Effort))
        {
            facts.Add(agent.Effort);
        }

        facts.Add(BoardText.Elapsed((agent.IsLive ? clockMs : EndOf(agent)) - agent.StartedAtMs));
        if (agent.Tokens > 0)
        {
            facts.Add(BoardText.Tokens(agent.Tokens) + " tokens");
        }

        if (agent.CostUsd is double usd && usd > 0)
        {
            facts.Add(BoardText.Cost(usd));
        }

        bool isAmber = agent.IsLive && (isSilent || isQuiet || agent.Status == AgentStatus.Waiting);
        return new BoardRow(agent, string.Join(" · ", facts.Where(f => f.Length > 0)), agent.IsLive ? agent.Activity : agent.Result, isAmber);
    }

    private string BuildSignature()
    {
        var text = new StringBuilder();
        foreach (BoardGroup group in Groups)
        {
            text.Append(group.SessionName).Append('\u001f').Append(group.Title).Append('\u001f').Append(group.IsSilent ? '1' : '0').Append('\u001e');
            foreach (BoardRow row in group.Rows)
            {
                text.Append(row.Agent.Id).Append('\u001f')
                    .Append((int)row.Agent.Status).Append('\u001f')
                    .Append(row.Agent.Title).Append('\u001f')
                    .Append(row.Facts).Append('\u001f')
                    .Append(row.Note).Append('\u001f')
                    .Append(row.IsAmber ? '1' : '0').Append('\u001e');
            }
        }

        return text.ToString();
    }
}
