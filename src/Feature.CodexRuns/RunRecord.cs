namespace Feature.CodexRuns;

/// <summary>One run as the Codex plugin's <c>state.json</c> has it.</summary>
/// <param name="File">The records file it stands in.</param>
/// <param name="Id">The plugin's id of the run.</param>
/// <param name="SessionId">The Claude session that started it; null when the record has none.</param>
/// <param name="Folder">The project folder; empty when the record has none.</param>
/// <param name="Status">What the record says; <see cref="CodexRunStatus.Running"/> is only a claim until the process was looked at.</param>
/// <param name="CreatedAtMs">When the record was made, Unix milliseconds: the closest to its launch line.</param>
/// <param name="StartedAtMs">When the run started; the record's making while it is queued.</param>
/// <param name="EndedAtMs">When it ended; null while the record says it runs.</param>
/// <param name="ProcessId">The process that runs it; null when the record has none.</param>
/// <param name="LogFile">Its log; null when the record has none.</param>
/// <param name="ThreadId">Codex's id of the conversation; null until Codex has answered with one.</param>
/// <param name="Result">The first line of its answer or its error; empty while the record says it runs.</param>
internal sealed record RunRecord(
    string File, string Id, string? SessionId, string Folder, CodexRunStatus Status, long CreatedAtMs, long StartedAtMs,
    long? EndedAtMs, int? ProcessId, string? LogFile, string? ThreadId, string Result);
