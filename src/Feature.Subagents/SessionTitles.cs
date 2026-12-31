using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Feature.Subagents;

/// <summary>
/// The titles the desktop app gives its sessions, read from its session store: the record
/// <c>local_&lt;uuid&gt;.json</c> of a session, anywhere under the root, carries its
/// <c>title</c>. A title is looked up again at most every <see cref="RefreshEvery"/>, and the
/// record is read again only when its write time changed. Read-only. The memo lives as long as
/// this instance; use it from one thread at a time.
/// </summary>
public sealed class SessionTitles
{
    /// <summary>How long a title is answered from memory before its record is looked at again.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(30);

    private readonly string? _root;
    private readonly Dictionary<string, Memo> _memo = new(StringComparer.Ordinal);

    /// <summary>Creates the reader over the session store at <paramref name="root"/>; null answers no title. Nothing is read yet.</summary>
    public SessionTitles(string? root)
    {
        _root = root;
    }

    /// <summary>
    /// The title of the session <paramref name="hostSessionId"/> (<c>local_&lt;uuid&gt;</c>).
    /// Null when the store is null, the id is not a desktop session id
    /// (<see cref="SessionLink.IsHostSessionId"/>), or no title was ever read for it: no record
    /// of that name was found, or the record had none yet. A title once read is kept for this
    /// instance's life while its record cannot be found or read, or carries no title.
    /// </summary>
    public string? TitleOf(string? hostSessionId, DateTime utcNow)
    {
        if (_root is null || !SessionLink.IsHostSessionId(hostSessionId))
        {
            return null;
        }

        string id = hostSessionId!;
        if (_memo.TryGetValue(id, out Memo memo) && utcNow - memo.CheckedUtc < RefreshEvery)
        {
            return memo.Title;
        }

        string? path = memo.Path is not null && File.Exists(memo.Path) ? memo.Path : Find(_root, id);
        string? title = memo.Title;
        DateTime written = memo.LastWriteUtc;
        if (path is not null)
        {
            try
            {
                DateTime now = File.GetLastWriteTimeUtc(path);
                if (now != memo.LastWriteUtc || !string.Equals(path, memo.Path, StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var reader = new StreamReader(stream);
                    title = ParseTitle(reader.ReadToEnd()) ?? title;
                    written = now;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The app is writing the record: the title read before stays, and the next look tries again.
            }
        }

        _memo[id] = new Memo(path, written, title, utcNow);
        return title;
    }

    /// <summary>
    /// The <c>title</c> of a session record's text: the root object's property of that name when
    /// it is a string with something other than white space in it, trimmed. Null for anything
    /// else, malformed JSON and a title that is not valid text included. Throws
    /// <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public static string? ParseTitle(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("title", out JsonElement title)
                || title.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            string? text = title.GetString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // Malformed JSON, or a title that is not valid text (half a surrogate pair).
            return null;
        }
    }

    // The store keeps its records two folders down (account, then organization); the id is a
    // checked desktop session id, so the pattern names one file and holds no wildcard.
    private static string? Find(string root, string id)
    {
        try
        {
            foreach (string path in Directory.EnumerateFiles(root, id + ".json", SearchOption.AllDirectories))
            {
                return path;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing found this time.
        }

        return null;
    }

    private readonly record struct Memo(string? Path, DateTime LastWriteUtc, string? Title, DateTime CheckedUtc);
}
