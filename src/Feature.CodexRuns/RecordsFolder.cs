using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Feature.CodexRuns;

/// <summary>
/// The Codex plugin's state folder: every <c>&lt;project&gt;-&lt;hash&gt;\state.json</c> lists one
/// project's runs (at most 50, the plugin drops older ones). A file is read again only when its
/// size or write time changed; one that cannot be read or parsed (the plugin empties the file and
/// then writes it) keeps its last good reading. A look at a file costs more than all the rest and
/// most projects are idle, so those are looked at less often (<see cref="ICodexRuns.IdleLookEvery"/>).
/// Of each file only the runs that may still be shown stay in memory. Read-only.
/// </summary>
internal sealed class RecordsFolder
{
    private const string FileName = "state.json";

    private readonly string? _root;
    private Dictionary<string, Memo> _memo = new(StringComparer.OrdinalIgnoreCase);

    internal RecordsFolder(string? root)
    {
        _root = root;
    }

    /// <summary>The runs whose record says they run, and those that ended within <see cref="ICodexRuns.MaxAge"/> before <paramref name="utcNow"/>.</summary>
    internal List<RunRecord> Read(DateTime utcNow)
    {
        var records = new List<RunRecord>();
        if (_root is null || !Directory.Exists(_root))
        {
            return records;
        }

        long oldestEndMs = OldestEndMs(utcNow);
        var next = new Dictionary<string, Memo>(_memo.Count, StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string folder in Directory.EnumerateDirectories(_root))
            {
                string path = Path.Combine(folder, FileName);
                if (Look(path, utcNow) is not Memo memo)
                {
                    continue;
                }

                next[path] = memo;
                foreach (RunRecord record in memo.Records)
                {
                    if (record.EndedAtMs is not long end || end >= oldestEndMs)
                    {
                        records.Add(record);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder cannot be listed to its end: what was found so far, and the next call lists it again.
            foreach ((string path, Memo memo) in _memo)
            {
                next.TryAdd(path, memo);
            }
        }

        _memo = next;
        return records;
    }

    /// <summary>The same run as its file has it at this moment; <paramref name="record"/> itself when it is not there any more.</summary>
    internal RunRecord Again(RunRecord record, DateTime utcNow)
    {
        if (Look(record.File, utcNow) is Memo memo)
        {
            _memo[record.File] = memo;
            foreach (RunRecord other in memo.Records)
            {
                if (other.Id == record.Id)
                {
                    return other;
                }
            }
        }

        return record;
    }

    private static long OldestEndMs(DateTime utcNow) => new DateTimeOffset(utcNow - ICodexRuns.MaxAge).ToUnixTimeMilliseconds();

    private Memo? Look(string path, DateTime utcNow)
    {
        Memo? known = _memo.TryGetValue(path, out Memo? memo) ? memo : null;
        if (known is not null && utcNow - known.LastWriteUtc > ICodexRuns.MaxAge && utcNow - known.LookedUtc < ICodexRuns.IdleLookEvery)
        {
            return known;
        }

        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return null;
            }

            long length = file.Length;
            DateTime written = file.LastWriteTimeUtc;
            if (known is not null && known.Length == length && known.LastWriteUtc == written)
            {
                return known with { LookedUtc = utcNow };
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using JsonDocument document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("jobs", out JsonElement jobs)
                || jobs.ValueKind != JsonValueKind.Array)
            {
                return known;
            }

            long oldestEndMs = OldestEndMs(utcNow);
            var records = new List<RunRecord>();
            foreach (JsonElement job in jobs.EnumerateArray())
            {
                if (Record(path, job) is RunRecord record && (record.EndedAtMs is not long end || end >= oldestEndMs))
                {
                    records.Add(record);
                }
            }

            return new Memo(length, written, utcNow, records);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Being written: the last good reading stays, with its old size and time, so the next call tries again.
            return known;
        }
    }

    // Null for a record that is no run: without an id, a status or a time.
    private static RunRecord? Record(string file, JsonElement job)
    {
        if (job.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? id = Json.Text(job, "id");
        string? word = Json.Text(job, "status");
        long? created = Json.TimeMs(job, "createdAt");
        if (id is null || word is null || (Json.TimeMs(job, "startedAt") ?? created) is not long started)
        {
            return null;
        }

        CodexRunStatus status = word switch
        {
            "running" or "queued" => CodexRunStatus.Running,
            "failed" => CodexRunStatus.Failed,
            "cancelled" => CodexRunStatus.Stopped,
            _ => CodexRunStatus.Completed,
        };
        bool isRunning = status == CodexRunStatus.Running;
        int? processId = job.TryGetProperty("pid", out JsonElement pid) && pid.ValueKind == JsonValueKind.Number && pid.TryGetInt32(out int number) && number > 0
            ? number
            : null;
        return new RunRecord(
            file,
            id,
            Json.Text(job, "sessionId"),
            Json.Text(job, "workspaceRoot") ?? string.Empty,
            status,
            created ?? started,
            started,
            isRunning ? null : Json.TimeMs(job, "completedAt") ?? Json.TimeMs(job, "updatedAt") ?? started,
            processId,
            Json.Text(job, "logFile"),
            Json.Text(job, "threadId"),

            // While it runs the summary is the beginning of its prompt, and after an error or a cancelling it stays that.
            isRunning ? string.Empty : Words.FirstLine(Json.Text(job, "errorMessage") ?? (status == CodexRunStatus.Stopped ? null : Json.Text(job, "summary"))));
    }

    private sealed record Memo(long Length, DateTime LastWriteUtc, DateTime LookedUtc, List<RunRecord> Records);
}
