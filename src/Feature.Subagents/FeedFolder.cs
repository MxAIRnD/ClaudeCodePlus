using System;
using System.Collections.Generic;
using System.IO;

namespace Feature.Subagents;

/// <summary>
/// The folder the subagents-feed mod publishes into: every <c>*.json</c> directly under it is one
/// session's feed (<see cref="FeedFile"/>). A feed is read again only when its file's size or
/// write time changed; one that cannot be read or parsed at the moment (the mod may be writing
/// it) keeps its last good reading. Read-only. The memo lives as long as this instance; use it
/// from one thread at a time.
/// </summary>
public sealed class FeedFolder
{
    /// <summary>A feed file not written for this long is left out: nothing in it is still worth showing.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(36);

    private readonly string? _root;
    private Dictionary<string, Memo> _memo = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates the reader over <paramref name="root"/>; null reads as an empty folder. Nothing is read yet.</summary>
    public FeedFolder(string? root)
    {
        _root = root;
    }

    /// <summary>
    /// The feeds written within <see cref="MaxAge"/> before <paramref name="utcNow"/>, in no
    /// particular order. Empty when the folder is null, missing or cannot be listed.
    /// </summary>
    public IReadOnlyList<SessionFeed> Read(DateTime utcNow)
    {
        var feeds = new List<SessionFeed>();
        if (_root is null || !Directory.Exists(_root))
        {
            return feeds;
        }

        List<FileInfo> files;
        try
        {
            files = new List<FileInfo>(new DirectoryInfo(_root).EnumerateFiles("*.json", SearchOption.TopDirectoryOnly));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return feeds;
        }

        Dictionary<string, Memo> previous = _memo;
        var next = new Dictionary<string, Memo>(files.Count, StringComparer.OrdinalIgnoreCase);
        foreach (FileInfo file in files)
        {
            long length;
            DateTime written;
            try
            {
                length = file.Length;
                written = file.LastWriteTimeUtc;
            }
            catch (IOException)
            {
                continue;
            }

            if (utcNow - written > MaxAge)
            {
                continue;
            }

            bool isKnown = previous.TryGetValue(file.FullName, out Memo memo);
            if (!isKnown || memo.Length != length || memo.LastWriteUtc != written)
            {
                SessionFeed? feed = FeedFile.TryRead(file.FullName);
                if (feed is not null)
                {
                    memo = new Memo(length, written, feed);
                }
                else if (!isKnown)
                {
                    continue;
                }

                // Unreadable right now and known before: the last good reading stays, with its old
                // size and time, so the next call tries the file again.
            }

            next[file.FullName] = memo;
            feeds.Add(memo.Feed);
        }

        _memo = next;
        return feeds;
    }

    private readonly record struct Memo(long Length, DateTime LastWriteUtc, SessionFeed Feed);
}
