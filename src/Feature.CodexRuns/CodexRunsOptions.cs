namespace Feature.CodexRuns;

/// <summary>Where the files that tell of Codex runs lie. Filled by the composition root.</summary>
public sealed class CodexRunsOptions
{
    /// <summary>
    /// The Codex plugin's state folder, normally
    /// <c>~\.claude\plugins\data\codex-openai-codex\state</c>: one folder per project, each with
    /// a <c>state.json</c> that lists its runs. Null: there are never any runs.
    /// </summary>
    public string? StateRoot { get; init; }

    /// <summary>
    /// The launch log, normally <c>~\.claude\logs\codex-companion-audit.jsonl</c>: one line per
    /// launch with the command line it was started with, the only place that names a run's title,
    /// model and effort. Written by a wrapper around the plugin, not by the plugin. Null or
    /// missing: runs have no title, model or effort.
    /// </summary>
    public string? LaunchLog { get; init; }

    /// <summary>
    /// Codex's own folder of conversations, normally <c>~\.codex\sessions</c>
    /// (<c>%CODEX_HOME%\sessions</c> when that variable is set): one
    /// <c>rollout-*-&lt;thread id&gt;.jsonl</c> per conversation, somewhere under it, with the
    /// token counts. Null or missing: runs have 0 tokens.
    /// </summary>
    public string? ConversationsRoot { get; init; }
}
