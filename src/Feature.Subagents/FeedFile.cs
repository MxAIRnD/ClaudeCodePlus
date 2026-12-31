using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Feature.Subagents;

/// <summary>Reads one feed file the subagents-feed mod writes.</summary>
public static class FeedFile
{
    /// <summary>
    /// Parses a feed file's text: a JSON object with <c>sessionId</c> (a non-empty string) and
    /// <c>agents</c> (an array), and optionally <c>hostSessionId</c>, <c>cwd</c> (strings) and
    /// <c>at</c> (a number). An agent is an object with <c>id</c> (a non-empty string) and
    /// <c>startedAt</c> (a number); its other fields are optional: <c>title</c> (reads as the id
    /// when absent), <c>type</c>, <c>model</c>, <c>effort</c>, <c>activity</c>, <c>result</c>
    /// (strings), <c>source</c> (<c>list</c> makes it stoppable), <c>status</c>
    /// (<c>running</c>, <c>waiting</c>, <c>completed</c>, <c>failed</c>, <c>killed</c>; anything
    /// else reads as completed), <c>endedAt</c>, <c>activeAt</c> (reads as <c>startedAt</c> when
    /// absent), <c>tokens</c>, <c>costUsd</c> (numbers). An array item that is not such an agent
    /// is skipped. A string that is not valid text (half a surrogate pair, as a cut through an
    /// emoji leaves) reads as absent, and the rest of the feed is kept. Null for anything else,
    /// malformed JSON included; no other exception leaves this method. <paramref name="name"/> is
    /// the file's name without its extension, kept as <see cref="SessionFeed.Name"/>. Throws
    /// <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public static SessionFeed? Parse(string name, string json)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? sessionId = Text(root, "sessionId");
            if (string.IsNullOrEmpty(sessionId))
            {
                return null;
            }

            if (!root.TryGetProperty("agents", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var agents = new List<AgentEntry>(list.GetArrayLength());
            foreach (JsonElement item in list.EnumerateArray())
            {
                AgentEntry? agent = Agent(item);
                if (agent is not null)
                {
                    agents.Add(agent);
                }
            }

            string? host = Text(root, "hostSessionId");
            return new SessionFeed(name, sessionId, string.IsNullOrEmpty(host) ? null : host, Text(root, "cwd") ?? string.Empty, Integer(root, "at") ?? 0, agents);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            // Malformed JSON, or a property's name that is not valid text (the mod writes no such name).
            return null;
        }
    }

    /// <summary>
    /// Reads and parses the file at <paramref name="path"/>, its name without the extension
    /// becoming <see cref="SessionFeed.Name"/>: null when it is missing, cannot be read (the mod
    /// may be writing it), or is not a feed file. The file is opened so that the mod can write,
    /// replace or remove it meanwhile. Throws <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public static SessionFeed? TryRead(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return Parse(Path.GetFileNameWithoutExtension(path), reader.ReadToEnd());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static AgentEntry? Agent(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        string? id = Text(item, "id");
        long? startedAt = Integer(item, "startedAt");
        if (string.IsNullOrEmpty(id) || startedAt is not long started)
        {
            return null;
        }

        string? title = Text(item, "title");
        double? cost = item.TryGetProperty("costUsd", out JsonElement usd) && usd.ValueKind == JsonValueKind.Number && usd.TryGetDouble(out double d) ? d : null;
        return new AgentEntry(
            id,
            string.IsNullOrWhiteSpace(title) ? id : title,
            Text(item, "type") ?? string.Empty,
            string.Equals(Text(item, "source"), "list", StringComparison.Ordinal),
            NullIfEmpty(Text(item, "model")),
            NullIfEmpty(Text(item, "effort")),
            Status(Text(item, "status")),
            started,
            Integer(item, "endedAt"),
            Integer(item, "activeAt") ?? started,
            Math.Max(0, Integer(item, "tokens") ?? 0),
            cost,
            Text(item, "activity") ?? string.Empty,
            Text(item, "result") ?? string.Empty);
    }

    private static AgentStatus Status(string? word) => word switch
    {
        "running" => AgentStatus.Running,
        "waiting" => AgentStatus.Waiting,
        "failed" => AgentStatus.Failed,
        "killed" => AgentStatus.Killed,
        _ => AgentStatus.Completed,
    };

    private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    // A string with half a surrogate pair in it (a cut through an emoji, written as an escape) is
    // no text: it reads as absent, and the rest of the feed is kept.
    private static string? Text(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // A JavaScript clock may hand out fractions of a millisecond: those read as the whole part.
    private static long? Integer(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        if (value.TryGetInt64(out long n))
        {
            return n;
        }

        return value.TryGetDouble(out double d) && !double.IsNaN(d) && Math.Abs(d) < 9e18 ? (long)d : null;
    }
}
