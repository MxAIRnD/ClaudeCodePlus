using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Feature.Subagents;

/// <summary>
/// Which desktop session an engine session id belongs to, read from the desktop app's session
/// store: the record <c>local_&lt;uuid&gt;.json</c> of a session carries the engine's id as
/// <c>cliSessionId</c>. For sessions without a feed file, which would tell it. Only the beginning
/// of a record is read, and only of those written within <see cref="MaxAge"/>. Read-only. What was
/// found is kept for this instance's life: after <c>/clear</c> the record names the new id only,
/// and the old one still belongs to the session. Use it from one thread at a time.
/// </summary>
public sealed class SessionHosts
{
    /// <summary>How long after a look through the store the next one may follow, for an id that was not found.</summary>
    public static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(30);

    /// <summary>A record not written for this long is passed over: its session has done nothing that is still shown.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(48);

    // The id stands in the first kilobyte of a record that may have hundreds.
    private const int HeadLength = 16 * 1024;

    private readonly string? _root;
    private readonly Dictionary<string, string> _hosts = new(StringComparer.Ordinal);
    private DateTime? _lookedUtc;

    /// <summary>Creates the reader over the session store at <paramref name="root"/>; null answers no session. Nothing is read yet.</summary>
    public SessionHosts(string? root)
    {
        _root = root;
    }

    /// <summary>
    /// The desktop app's id (<c>local_&lt;uuid&gt;</c>) of the session the engine calls
    /// <paramref name="sessionId"/>. Null for null, for a session the desktop app did not start,
    /// and while no record names it; an id not found is looked for again after
    /// <see cref="LookEvery"/>. Of two records with the same engine id the one written last counts.
    /// </summary>
    public string? HostOf(string? sessionId, DateTime utcNow)
    {
        if (sessionId is null)
        {
            return null;
        }

        if (!_hosts.ContainsKey(sessionId) && _root is not null && (_lookedUtc is not DateTime looked || utcNow - looked >= LookEvery))
        {
            _lookedUtc = utcNow;
            Look(_root, utcNow);
        }

        return _hosts.GetValueOrDefault(sessionId);
    }

    private void Look(string root, DateTime utcNow)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        byte[] head = new byte[HeadLength];
        try
        {
            IEnumerable<FileInfo> records = new DirectoryInfo(root)
                .EnumerateFiles("local_*.json", SearchOption.AllDirectories)
                .Where(f => utcNow - f.LastWriteTimeUtc <= MaxAge)
                .OrderByDescending(f => f.LastWriteTimeUtc);
            foreach (FileInfo record in records)
            {
                string host = Path.GetFileNameWithoutExtension(record.Name);
                if (SessionLink.IsHostSessionId(host) && SessionIdIn(record.FullName, head) is string sessionId && found.Add(sessionId))
                {
                    _hosts[sessionId] = host;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not there, or changing at the moment: the next look goes through it again.
        }
    }

    private static string? SessionIdIn(string path, byte[] head)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
            int length = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            var reader = new Utf8JsonReader(head.AsSpan(0, length), isFinalBlock: false, state: default);
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                bool isSessionId = reader.ValueTextEquals("cliSessionId"u8);
                if (!reader.Read())
                {
                    return null;
                }

                if (isSessionId)
                {
                    return reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
                }

                if (!reader.TrySkip())
                {
                    return null;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Being written, or no such record.
        }

        return null;
    }
}
