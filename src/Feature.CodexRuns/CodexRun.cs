namespace Feature.CodexRuns;

/// <summary>Where a Codex run stands.</summary>
public enum CodexRunStatus
{
    /// <summary>It runs, or is about to: its record says so and its process is there.</summary>
    Running,

    /// <summary>It ended with an answer.</summary>
    Completed,

    /// <summary>It ended on an error.</summary>
    Failed,

    /// <summary>It was cancelled, or its process is gone while its record still says it runs.</summary>
    Stopped,
}

/// <summary>One run of Codex started from Claude Code, put together from the files that tell of it.</summary>
/// <param name="Id">The Codex plugin's id of the run (<c>task-...</c>).</param>
/// <param name="SessionId">The engine's id of the Claude session that started it; null when the record has none.</param>
/// <param name="Folder">The folder it works in; empty when the record has none.</param>
/// <param name="Title">The task's title, from the name of its prompt file in the launch log; <see cref="ICodexRuns.UntitledRun"/> for a run that is not there.</param>
/// <param name="Model">The model as the launch names it (<c>gpt-6.3-astra</c>); null when the launch log does not tell.</param>
/// <param name="Effort">The effort level as the launch names it (<c>xhigh</c>); null when the launch log does not tell.</param>
/// <param name="Status">Where it stands.</param>
/// <param name="StartedAtMs">When it started, Unix milliseconds.</param>
/// <param name="EndedAtMs">When it ended; null while it runs. For one whose process is gone, the last sign of life it left.</param>
/// <param name="ActiveAtMs">The last sign of life: the later of the last writes to its log and to Codex's own file of the conversation; its start when there is neither. For an ended one, its end.</param>
/// <param name="Tokens">The tokens of its latest request, input and output: what the conversation has grown to. 0 when unknown. For an ended one, as of its end: a later run may take the conversation up again.</param>
/// <param name="Activity">What it did last, while it runs: the last action its log tells of (not the title or the text of a message it quotes), a command cut to its program's file name (<c>Command completed: powershell.exe</c>). Empty when unknown or ended.</param>
/// <param name="Result">The first line of its error, or of its answer, once it ended, without a heading's <c>#</c> marks and cut to 300 characters. Empty while it runs, for one whose process is gone, and for a cancelled one without an error.</param>
public sealed record CodexRun(
    string Id, string? SessionId, string Folder, string Title, string? Model, string? Effort, CodexRunStatus Status,
    long StartedAtMs, long? EndedAtMs, long ActiveAtMs, long Tokens, string Activity, string Result);
