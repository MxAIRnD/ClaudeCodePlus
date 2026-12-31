using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Feature.Subagents;

/// <summary>
/// The Claude desktop app's link to one of its sessions,
/// <c>claude://claude.ai/epitaxy/local_&lt;uuid&gt;</c>: the app's own form of the link, the one
/// its session page's URL carries (checked on Claude desktop 20.10192.1, 2026-12-31).
/// </summary>
public static class SessionLink
{
    private const string Route = "claude://claude.ai/epitaxy/";
    private const string Prefix = "local_";

    /// <summary>
    /// Whether <paramref name="id"/> is a desktop session id: <c>local_</c> followed by a UUID in
    /// its 8-4-4-4-12 hexadecimal form, and nothing else. False for null.
    /// </summary>
    public static bool IsHostSessionId(string? id)
    {
        if (id is null || id.Length != Prefix.Length + 36 || !id.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 0; i < 36; i++)
        {
            char c = id[Prefix.Length + i];
            bool isDash = i is 8 or 13 or 18 or 23;
            if (isDash ? c != '-' : !Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// The link that opens the session <paramref name="hostSessionId"/> in the app; null when it
    /// is not a desktop session id (<see cref="IsHostSessionId"/>), so that nothing but such a
    /// link is ever handed to the shell. Pure.
    /// </summary>
    public static string? Build(string? hostSessionId) => IsHostSessionId(hostSessionId) ? Route + hostSessionId : null;

    /// <summary>
    /// Starts the link (<see cref="Build"/>) through the Windows shell, which hands it to the
    /// registered <c>claude://</c> handler: the app comes to the front with that session shown.
    /// Returns as soon as the shell has accepted the link. False when the id is not a desktop
    /// session id, or Windows has no handler for <c>claude://</c> or refuses to start it.
    /// </summary>
    public static bool Open(string? hostSessionId)
    {
        string? link = Build(hostSessionId);
        if (link is null)
        {
            return false;
        }

        try
        {
            using Process? handler = Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
