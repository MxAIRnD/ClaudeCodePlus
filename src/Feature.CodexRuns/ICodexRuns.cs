using System;
using System.Collections.Generic;

namespace Feature.CodexRuns;

/// <summary>
/// The runs of Codex started from Claude Code on this computer. Everything is read and nothing is
/// written: the Codex plugin's own <c>status</c> command rewrites the records it reads, this does
/// not. What was read stays in memory for the life of the instance, and a file is read again only
/// when it changed. Use it from one thread at a time.
/// </summary>
public interface ICodexRuns
{
    /// <summary>The title of a run the launch log does not name.</summary>
    public const string UntitledRun = "Codex Task";

    /// <summary>A run that ended longer ago than this is left out.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>How often a project is looked at whose records were not written for <see cref="MaxAge"/>: its next run is told up to this much later. Every other project is looked at in every reading.</summary>
    public static readonly TimeSpan IdleLookEvery = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The runs that run now and those that ended within <see cref="MaxAge"/> before
    /// <paramref name="utcNow"/>, in no particular order. A record says <c>running</c> for ever
    /// when its process was killed, so a run counts as running only while the process it names
    /// is there and is not a younger one that got the same number (one that began more than a
    /// minute after <see cref="CodexRun.StartedAtMs"/>); otherwise it is <see cref="CodexRunStatus.Stopped"/>. A file that is
    /// missing costs only what it would have told: a run without a launch line is called
    /// <see cref="UntitledRun"/>, one without Codex's own file has 0 tokens, and a records file
    /// that is gone takes its runs with it. What was read of a file that cannot be read or parsed
    /// at the moment stays, and the next call reads it again. Empty when there are no records.
    /// Throws nothing for the state of the files.
    /// </summary>
    IReadOnlyList<CodexRun> Read(DateTime utcNow);
}
