using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Feature.CodexRuns;

/// <summary>
/// Codex's own file of one conversation, <c>rollout-*-&lt;thread id&gt;.jsonl</c> somewhere under
/// its folder (by the day the conversation began, which for a resumed one is not the run's day),
/// for the token counts in it. Codex packs the files of old conversations
/// (<c>.jsonl.zst</c>): those are not read. Read-only.
/// </summary>
internal sealed class ConversationFile
{
    private static readonly TimeSpan LookAgainAfter = TimeSpan.FromSeconds(10);

    private readonly string? _root;
    private string? _path;
    private DateTime? _lookedUtc;
    private long _readTo;
    private bool _isDone;

    internal ConversationFile(string? root, string threadId)
    {
        _root = root;
        ThreadId = threadId;
    }

    internal string ThreadId { get; }

    /// <summary>The tokens of the latest request, input and output; 0 while unknown.</summary>
    internal long Tokens { get; private set; }

    /// <summary>When Codex last wrote to the file, Unix milliseconds; 0 while there is none.</summary>
    internal long WrittenAtMs { get; private set; }

    /// <summary>
    /// Reads what was added to the file. A file not found yet is looked for again after
    /// <see cref="LookAgainAfter"/> while the run runs; for an ended run all of it is done once,
    /// and what was written after <paramref name="endedAtMs"/> is passed over: another run may
    /// have taken the conversation up again.
    /// </summary>
    internal void Update(DateTime utcNow, bool isRunning, long? endedAtMs)
    {
        if (_isDone)
        {
            return;
        }

        try
        {
            if (_path is not null && !File.Exists(_path))
            {
                // Packed or moved away: what was read stays.
                _path = null;
            }

            if (_path is null && (!isRunning || _lookedUtc is not DateTime looked || utcNow - looked >= LookAgainAfter))
            {
                _lookedUtc = utcNow;
                _path = Find();
            }

            if (_path is not null)
            {
                ReadOn(_path, endedAtMs);
            }

            _isDone = !isRunning;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Somebody else has it at the moment: the next call tries again.
        }
    }

    private void ReadOn(string path, long? endedAtMs)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        // Asked through the open file: Codex keeps it open, and until it is closed the folder's entry lags behind.
        WrittenAtMs = new DateTimeOffset(File.GetLastWriteTimeUtc(stream.SafeFileHandle)).ToUnixTimeMilliseconds();
        if (stream.Length < _readTo || endedAtMs is not null)
        {
            // Another file; or the end is known only now, and what was read last may be from after it.
            _readTo = 0;
        }

        _readTo = TailLines.Visit(stream, _readTo, line =>
        {
            if (line.IndexOf("\"token_count\""u8) < 0 || TokensOf(line, endedAtMs) is not long tokens)
            {
                return false;
            }

            Tokens = tokens;
            return true;
        });
    }

    private static long? TokensOf(ReadOnlySpan<byte> line, long? endedAtMs)
    {
        try
        {
            var reader = new Utf8JsonReader(line);
            using JsonDocument document = JsonDocument.ParseValue(ref reader);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && !(Json.TimeMs(document.RootElement, "timestamp") > endedAtMs)
                && document.RootElement.TryGetProperty("payload", out JsonElement payload) && payload.ValueKind == JsonValueKind.Object
                && Json.Text(payload, "type") == "token_count"
                && payload.TryGetProperty("info", out JsonElement info) && info.ValueKind == JsonValueKind.Object
                && info.TryGetProperty("last_token_usage", out JsonElement usage) && usage.ValueKind == JsonValueKind.Object
                && usage.TryGetProperty("total_tokens", out JsonElement total) && total.ValueKind == JsonValueKind.Number && total.TryGetInt64(out long tokens)
                ? tokens
                : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private string? Find()
    {
        // The id goes into a search pattern: nothing but letters, digits and dashes.
        if (_root is null || !Directory.Exists(_root) || !ThreadId.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            return null;
        }

        return Directory.EnumerateFiles(_root, "rollout-*-" + ThreadId + ".jsonl", SearchOption.AllDirectories).MaxBy(File.GetLastWriteTimeUtc);
    }
}
