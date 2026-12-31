using System;
using System.IO;

namespace Feature.Subagents;

/// <summary>
/// A request to stop a running subagent, left for the subagents-feed mod of its session: an empty
/// file <c>&lt;feed root&gt;\stop\&lt;session&gt;\&lt;agent id&gt;</c>. The mod looks there every
/// two seconds, calls the engine's TaskStop for each running agent named, and removes the file.
/// </summary>
public static class StopRequest
{
    private const string Folder = "stop";

    /// <summary>
    /// The request's file for the agent <paramref name="agentId"/> of the session whose feed is
    /// named <paramref name="sessionName"/> (<see cref="SessionFeed.Name"/>). Null when
    /// <paramref name="feedRoot"/> is null, or when either name is not a plain file name (empty,
    /// <c>.</c>, <c>..</c>, or with a character Windows does not allow in one, a separator
    /// included): a request never leaves its folder. Pure.
    /// </summary>
    public static string? PathFor(string? feedRoot, string? sessionName, string? agentId) =>
        feedRoot is null || !IsPlainName(sessionName) || !IsPlainName(agentId)
            ? null
            : Path.Combine(feedRoot, Folder, sessionName!, agentId!);

    /// <summary>
    /// Creates the request's file (<see cref="PathFor"/>) and its folders. True when the file is
    /// there afterwards; false when there is no path for it, or it could not be created.
    /// </summary>
    public static bool Write(string? feedRoot, string? sessionName, string? agentId)
    {
        string? path = PathFor(feedRoot, sessionName, agentId);
        if (path is null)
        {
            return false;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using FileStream file = new(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsPlainName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name != "."
        && name != ".."
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
}
