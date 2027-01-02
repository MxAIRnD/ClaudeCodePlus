using System;
using System.Collections.Generic;
using System.Linq;
using Feature.CodexRuns;

namespace Feature.Subagents;

/// <summary>
/// Puts the runs of Codex among the sessions' subagents. To the engine such a run is a plain shell
/// command, so no feed has it: its session is told by the engine's session id in its record.
/// </summary>
public static class CodexAgents
{
    /// <summary>What stands for the model of a run that names none (<see cref="AgentEntry.Type"/>).</summary>
    public const string AgentType = "Codex";

    /// <summary>
    /// The feeds with each run added to its session's agents as an entry with
    /// <see cref="AgentEntry.IsCodex"/> set. The session is the feed with the run's session id;
    /// else the one with the desktop id <paramref name="hostOf"/> gives for that id (it is asked
    /// only then, and may answer null). A session with no feed gets one that holds its runs, named
    /// by the desktop id, else by the engine's, with no writing time (<see cref="SessionFeed.AtMs"/>
    /// 0). Runs without a session id are put together by their folder, in any case of its letters;
    /// its path is the name then, <see cref="AgentType"/> when there is none. The agents stay in
    /// the order of their start. The feeds given are not changed. Pure but for
    /// <paramref name="hostOf"/>. Throws <see cref="ArgumentNullException"/> for a null argument.
    /// </summary>
    public static IReadOnlyList<SessionFeed> AddTo(IReadOnlyList<SessionFeed> feeds, IReadOnlyList<CodexRun> runs, Func<string, string?> hostOf)
    {
        ArgumentNullException.ThrowIfNull(feeds);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(hostOf);
        if (runs.Count == 0)
        {
            return feeds;
        }

        var all = new List<SessionFeed>(feeds);
        foreach (IGrouping<(string?, string), CodexRun> session in runs.GroupBy(r => (r.SessionId, r.SessionId is null ? r.Folder.ToUpperInvariant() : string.Empty)))
        {
            CodexRun first = session.First();
            string? host = null;
            int at = -1;
            if (first.SessionId is string id)
            {
                at = all.FindIndex(f => f.SessionId == id);
                if (at < 0)
                {
                    host = hostOf(id);
                    at = host is null ? -1 : all.FindIndex(f => f.HostSessionId == host);
                }
            }

            IEnumerable<AgentEntry> agents = session.OrderBy(r => r.StartedAtMs).Select(Entry);
            if (at >= 0)
            {
                all[at] = all[at] with { Agents = all[at].Agents.Concat(agents).OrderBy(a => a.StartedAtMs).ToList() };
            }
            else
            {
                string name = host ?? first.SessionId ?? (first.Folder.Length > 0 ? first.Folder : AgentType);
                all.Add(new SessionFeed(name, first.SessionId ?? string.Empty, host, first.Folder, 0, agents.ToList()));
            }
        }

        return all;
    }

    private static AgentEntry Entry(CodexRun run) => new(
        run.Id,
        run.Title,
        AgentType,
        IsStoppable: false,
        run.Model,
        run.Effort,
        run.Status switch
        {
            CodexRunStatus.Running => AgentStatus.Running,
            CodexRunStatus.Failed => AgentStatus.Failed,
            CodexRunStatus.Stopped => AgentStatus.Killed,
            _ => AgentStatus.Completed,
        },
        run.StartedAtMs,
        run.EndedAtMs,
        run.ActiveAtMs,
        run.Tokens,
        CostUsd: null,
        run.Activity,
        run.Result)
    {
        IsCodex = true,
    };
}
