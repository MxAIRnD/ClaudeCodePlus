using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Feature.CodexRuns;

/// <summary>One launch of Codex, as the launch log has it.</summary>
/// <param name="AtMs">When the line was written, Unix milliseconds: up to a few seconds after the run started.</param>
/// <param name="ProcessId">The process it started; 0 when the line has none.</param>
/// <param name="Folder">The folder the run was to work in.</param>
/// <param name="Title">The task's title (<see cref="Words.TitleOf"/>); null when the command line names no prompt file.</param>
/// <param name="Model">The <c>--model</c> of the command line; null without one.</param>
/// <param name="Effort">The <c>--effort</c> of the command line; null without one.</param>
/// <param name="IsBackground">Whether the process it started hands the run over to another one (<c>--background</c>).</param>
internal sealed record Launch(long AtMs, int ProcessId, string Folder, string? Title, string? Model, string? Effort, bool IsBackground);

/// <summary>
/// The log of Codex launches: JSON lines, appended to for years. Only what was added since the last
/// reading is read, at the first one only the file's last part. Read-only.
/// </summary>
internal sealed class LaunchLog
{
    private const long FirstRead = 1024 * 1024;
    private const long KeepMs = 7L * 24 * 60 * 60 * 1000;

    private readonly string? _path;
    private readonly List<Launch> _launches = new();
    private long _readTo = -1;

    internal LaunchLog(string? path)
    {
        _path = path;
    }

    /// <summary>The launches of the last days, after a look at what was added to the log.</summary>
    internal IReadOnlyList<Launch> Read(DateTime utcNow)
    {
        if (_path is null || !File.Exists(_path))
        {
            return _launches;
        }

        try
        {
            using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long length = stream.Length;
            if (length == _readTo)
            {
                return _launches;
            }

            if (length < _readTo)
            {
                // Cut short, or another file by the same name: from the start again. What was read stays true.
                _readTo = -1;
            }

            // The first part begins somewhere in a line: that one is no JSON and is passed over.
            long floor = _readTo >= 0 ? _readTo : Math.Max(0, length - FirstRead);
            long oldestMs = new DateTimeOffset(utcNow).ToUnixTimeMilliseconds() - KeepMs;
            var added = new List<Launch>();
            long next = TailLines.Visit(stream, floor, line =>
            {
                if (line.IndexOf("\"launch\""u8) >= 0 && Parse(line) is Launch launch)
                {
                    if (launch.AtMs < oldestMs)
                    {
                        return true;
                    }

                    if (!_launches.Contains(launch))
                    {
                        added.Add(launch);
                    }
                }

                return false;
            });
            _launches.RemoveAll(l => l.AtMs < oldestMs);
            _launches.AddRange(added);
            _readTo = next;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Being written: what was read stays, and the next call reads on.
        }

        return _launches;
    }

    // Null for a line that is not the launch of a task. Of the command line only its options are kept: it may carry the prompt.
    private static Launch? Parse(ReadOnlySpan<byte> line)
    {
        try
        {
            var reader = new Utf8JsonReader(line);
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Json.Text(root, "event") != "launch"
                || Json.TimeMs(root, "ts") is not long at
                || !root.TryGetProperty("args", out JsonElement args)
                || args.ValueKind != JsonValueKind.Array
                || args.GetArrayLength() == 0
                || Json.Text(args[0]) != "task")
            {
                return null;
            }

            int processId = root.TryGetProperty("childPid", out JsonElement pid) && pid.ValueKind == JsonValueKind.Number && pid.TryGetInt32(out int number) ? number : 0;
            return new Launch(
                at, processId, Option(args, "--cwd") ?? Json.Text(root, "cwd") ?? string.Empty,
                Words.TitleOf(Option(args, "--prompt-file")), Option(args, "--model"), Option(args, "--effort"),
                args.EnumerateArray().Any(a => Json.Text(a) == "--background"));
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Option(JsonElement args, string name)
    {
        for (int i = 1; i < args.GetArrayLength() - 1; i++)
        {
            if (Json.Text(args[i]) == name)
            {
                return Json.Text(args[i + 1]);
            }
        }

        return null;
    }
}
