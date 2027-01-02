namespace Feature.Subagents;

/// <summary>Where the subagents window reads and where it keeps its own settings. Filled by the composition root.</summary>
public sealed class SubagentsOptions
{
    /// <summary>
    /// The folder the subagents-feed mod publishes into, normally <c>~\.claude\subagents-feed</c>
    /// (<c>%CLAUDE_CONFIG_DIR%\subagents-feed</c> when that variable is set): one
    /// <c>&lt;session&gt;.json</c> per session, named by the desktop app's session id
    /// (<c>local_&lt;uuid&gt;</c>), and the stop requests under <c>stop\&lt;session&gt;\</c>.
    /// Null: there is never anything to show.
    /// </summary>
    public string? FeedRoot { get; init; }

    /// <summary>
    /// The desktop app's session store, normally <c>%APPDATA%\Claude\claude-code-sessions</c>:
    /// the window reads each shown session's <c>title</c> from its <c>local_&lt;uuid&gt;.json</c>
    /// record there, and finds the session of a Codex run by the <c>cliSessionId</c>
    /// (<see cref="SessionHosts"/>). Null: a session is named by its folder.
    /// </summary>
    public string? DesktopSessionsRoot { get; init; }

    /// <summary>
    /// The window's own settings file (<see cref="WindowSettings"/>): its place, its size,
    /// whether it is collapsed, when "Clear finished" was last pressed, whether it is docked and
    /// how wide, and the size of its text. Null: nothing is kept between starts.
    /// </summary>
    public string? SettingsFile { get; init; }
}
