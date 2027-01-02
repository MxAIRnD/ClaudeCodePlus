using System.Collections.Generic;

namespace Feature.Subagents;

/// <summary>Where a subagent's loop stands, as the subagents-feed mod publishes it.</summary>
public enum AgentStatus
{
    /// <summary>It runs.</summary>
    Running,

    /// <summary>It waits: for a permission, an answer or a message.</summary>
    Waiting,

    /// <summary>It ended with an answer.</summary>
    Completed,

    /// <summary>It ended on an error or a refusal.</summary>
    Failed,

    /// <summary>It was stopped, or cut off with its session.</summary>
    Killed,
}

/// <summary>One subagent of a session, as the subagents-feed mod publishes it, or one run of Codex (<see cref="CodexAgents"/>).</summary>
/// <param name="Id">The engine's id of the agent; the name of a stop request (<see cref="StopRequest"/>).</param>
/// <param name="Title">The task's title: the Agent call's description up to its first <c> | </c>.</param>
/// <param name="Type">The agent type (<c>opus56-high</c>, <c>Explore</c>, ...); <c>workflow</c> for a workflow script's agent.</param>
/// <param name="IsStoppable">Whether the mod can stop it: true for an agent of the engine's list, false for a workflow's.</param>
/// <param name="Model">The id of the model it runs on; null when unknown.</param>
/// <param name="Effort">Its effort level as written (<c>high</c>, <c>xhigh</c>, ...); null when unknown.</param>
/// <param name="Status">Where its loop stands.</param>
/// <param name="StartedAtMs">When it started, Unix milliseconds.</param>
/// <param name="EndedAtMs">When the mod saw it end; null while it runs.</param>
/// <param name="ActiveAtMs">When its figures (tokens, activity, status) last moved.</param>
/// <param name="Tokens">The tokens it has used: its latest request's input and all its output.</param>
/// <param name="CostUsd">The engine's own estimate in US dollars; null where it keeps none.</param>
/// <param name="Activity">What it is doing now; empty when unknown or ended.</param>
/// <param name="Result">The first telling line of its latest answer; empty until it has answered once, and kept while it runs again.</param>
public sealed record AgentEntry(
    string Id, string Title, string Type, bool IsStoppable, string? Model, string? Effort, AgentStatus Status,
    long StartedAtMs, long? EndedAtMs, long ActiveAtMs, long Tokens, double? CostUsd, string Activity, string Result)
{
    /// <summary>Whether it has not ended: <see cref="AgentStatus.Running"/> or <see cref="AgentStatus.Waiting"/>.</summary>
    public bool IsLive => Status is AgentStatus.Running or AgentStatus.Waiting;

    /// <summary>
    /// Whether it is a run of Codex: no feed tells of it, its state comes from Codex's own files,
    /// so a feed that is not written any more says nothing about it. False for a feed's agent.
    /// </summary>
    public bool IsCodex { get; init; }
}

/// <summary>
/// One session's feed: what the subagents-feed mod wrote to
/// <c>&lt;config dir&gt;\subagents-feed\&lt;name&gt;.json</c>.
/// </summary>
/// <param name="Name">The file's name without <c>.json</c>: the desktop app's session id (<c>local_&lt;uuid&gt;</c>), else the engine's.</param>
/// <param name="SessionId">The engine's session id (the desktop store's <c>cliSessionId</c>).</param>
/// <param name="HostSessionId">The desktop app's id of the session; null in a session the desktop app did not start.</param>
/// <param name="Cwd">The session's working folder; empty when the file has none.</param>
/// <param name="AtMs">When the file was written, Unix milliseconds; it keeps moving while an agent runs. 0 when the file has none.</param>
/// <param name="Agents">The session's subagents, by start time.</param>
public sealed record SessionFeed(string Name, string SessionId, string? HostSessionId, string Cwd, long AtMs, IReadOnlyList<AgentEntry> Agents);
