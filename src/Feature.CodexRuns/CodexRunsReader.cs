using System;
using System.Collections.Generic;
using System.IO;

namespace Feature.CodexRuns;

/// <summary>
/// Puts the runs together: the plugin's records say which there are, the processes whether they
/// still run, the launch log what they are called, their own logs what they do, and Codex's files
/// what they have used.
/// </summary>
internal sealed class CodexRunsReader : ICodexRuns
{
    // How far a run's record and its launch line may be apart. Seen: from 0.9 s before to 3.1 s after.
    private const long LaunchWindowMs = 10_000;

    private readonly RecordsFolder _records;
    private readonly LaunchLog _launchLog;
    private readonly string? _conversationsRoot;
    private Dictionary<string, Memo> _memo = new(StringComparer.Ordinal);

    internal CodexRunsReader(CodexRunsOptions options)
    {
        _records = new RecordsFolder(options.StateRoot);
        _launchLog = new LaunchLog(options.LaunchLog);
        _conversationsRoot = options.ConversationsRoot;
    }

    public IReadOnlyList<CodexRun> Read(DateTime utcNow)
    {
        List<RunRecord> records = _records.Read(utcNow);
        var next = new Dictionary<string, Memo>(records.Count, StringComparer.Ordinal);
        foreach (RunRecord record in records)
        {
            next[record.Id] = _memo.TryGetValue(record.Id, out Memo? memo) ? memo : new Memo();
        }

        _memo = next;
        var runs = new List<CodexRun>(records.Count);
        if (records.Count == 0)
        {
            return runs;
        }

        Dictionary<string, Launch> launches = Match(records, _launchLog.Read(utcNow));
        long oldestEndMs = new DateTimeOffset(utcNow - ICodexRuns.MaxAge).ToUnixTimeMilliseconds();
        foreach (RunRecord record in records)
        {
            CodexRun run = Run(record, _memo[record.Id], launches.GetValueOrDefault(record.Id), utcNow);
            if (run.EndedAtMs is not long end || end >= oldestEndMs)
            {
                runs.Add(run);
            }
        }

        return runs;
    }

    private CodexRun Run(RunRecord record, Memo memo, Launch? launch, DateTime utcNow)
    {
        bool isRunning = record.Status == CodexRunStatus.Running && !memo.IsGone;
        if (isRunning && !RunProcess.IsThere(record.ProcessId, record.StartedAtMs))
        {
            // It may have ended properly since its record was read: that is written before the process goes.
            record = _records.Again(record, utcNow);
            memo.IsGone = record.Status == CodexRunStatus.Running;
            isRunning = false;
        }

        if (record.ThreadId is not null && memo.Conversation?.ThreadId != record.ThreadId)
        {
            memo.Conversation = new ConversationFile(_conversationsRoot, record.ThreadId);
        }

        memo.Conversation?.Update(utcNow, isRunning, record.EndedAtMs);
        if (record.Status == CodexRunStatus.Running)
        {
            memo.LookAtLog(record.LogFile);
        }

        long lastSignMs = Math.Max(record.StartedAtMs, Math.Max(memo.LoggedAtMs, memo.Conversation?.WrittenAtMs ?? 0));
        long? endedAtMs = isRunning ? null : record.EndedAtMs ?? lastSignMs;
        return new CodexRun(
            record.Id,
            record.SessionId,
            record.Folder,
            launch?.Title ?? ICodexRuns.UntitledRun,
            launch?.Model,
            launch?.Effort,
            !isRunning && record.Status == CodexRunStatus.Running ? CodexRunStatus.Stopped : record.Status,
            record.StartedAtMs,
            endedAtMs,
            endedAtMs ?? lastSignMs,
            memo.Conversation?.Tokens ?? 0,
            isRunning ? memo.Action : string.Empty,
            record.Result);
    }

    // Each run's own launch line: the same folder, about the same time, the closest pairs first and
    // no line twice. While a run runs its process must be the line's too, but for one handed over to
    // the background: of runs started together each waits for its own line.
    private Dictionary<string, Launch> Match(List<RunRecord> records, IReadOnlyList<Launch> launches)
    {
        var pairs = new List<(bool IsByProcess, long Apart, RunRecord Record, Launch Launch)>();
        foreach (RunRecord record in records)
        {
            foreach (Launch launch in launches)
            {
                long apart = Math.Abs(launch.AtMs - record.CreatedAtMs);
                bool isByProcess = (record.ProcessId ?? _memo[record.Id].LaunchProcess) == launch.ProcessId;
                if (apart <= LaunchWindowMs && IsIn(launch.Folder, record.Folder)
                    && (isByProcess || record.ProcessId is null || launch.IsBackground))
                {
                    pairs.Add((isByProcess, apart, record, launch));
                }
            }
        }

        pairs.Sort((a, b) => a.IsByProcess != b.IsByProcess ? b.IsByProcess.CompareTo(a.IsByProcess) : a.Apart.CompareTo(b.Apart));
        var matched = new Dictionary<string, Launch>(StringComparer.Ordinal);
        var taken = new HashSet<Launch>(ReferenceEqualityComparer.Instance);
        foreach ((bool isByProcess, _, RunRecord record, Launch launch) in pairs)
        {
            if (matched.ContainsKey(record.Id) || !taken.Add(launch))
            {
                continue;
            }

            matched.Add(record.Id, launch);
            if (isByProcess)
            {
                // Remembered: an ended run's record names no process any more.
                _memo[record.Id].LaunchProcess = launch.ProcessId;
            }
        }

        return matched;
    }

    // The record has the project's root, the launch the folder it was typed in: that one or one below it.
    private static bool IsIn(string folder, string root)
    {
        string inner = folder.Replace('/', '\\').TrimEnd('\\');
        string outer = root.Replace('/', '\\').TrimEnd('\\');
        return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase)
            && (inner.Length == outer.Length || inner[outer.Length] == '\\');
    }

    /// <summary>What is known of one run from one reading to the next.</summary>
    private sealed class Memo
    {
        private long _logLength = -1;

        /// <summary>Its record says it runs, and its process was found gone: that is for good.</summary>
        internal bool IsGone { get; set; }

        /// <summary>The process its launch line was told by; null when it was told by the time alone.</summary>
        internal int? LaunchProcess { get; set; }

        internal ConversationFile? Conversation { get; set; }

        internal string Action { get; private set; } = string.Empty;

        internal long LoggedAtMs { get; private set; }

        internal void LookAtLog(string? path)
        {
            if (path is null)
            {
                return;
            }

            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length == _logLength)
                {
                    return;
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                long length = stream.Length;
                Action = RunLog.LastAction(stream);
                LoggedAtMs = new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeMilliseconds();
                _logLength = length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Being written: what was read stays, and the next call tries again.
            }
        }
    }
}
