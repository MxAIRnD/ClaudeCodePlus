using System;
using System.IO;

namespace Core.Infrastructure;

/// <summary>Where Claude, and Codex started from it, keep their local data on this machine, resolved from the environment.</summary>
internal static class ClaudeDataPaths
{
    private const string ConfigDirVariable = "CLAUDE_CONFIG_DIR";
    private const string CodexHomeVariable = "CODEX_HOME";

    /// <summary>The desktop app's session store: <c>%APPDATA%\Claude\claude-code-sessions</c>.</summary>
    internal static string DesktopSessionsRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude-code-sessions");

    /// <summary>
    /// The Claude Code projects folder: <c>%CLAUDE_CONFIG_DIR%\projects</c> when the variable is
    /// set and non-empty, otherwise <c>%USERPROFILE%\.claude\projects</c>.
    /// </summary>
    internal static string TerminalProjectsRoot() => Path.Combine(ConfigRoot(), "projects");

    /// <summary>
    /// Where the context-bar mod publishes its figures: <c>%CLAUDE_CONFIG_DIR%\context-bar</c>
    /// when the variable is set and non-empty, otherwise <c>%USERPROFILE%\.claude\context-bar</c>.
    /// </summary>
    internal static string ContextBarRoot() => Path.Combine(ConfigRoot(), "context-bar");

    /// <summary>
    /// Where the subagents-feed mod publishes each session's subagents:
    /// <c>%CLAUDE_CONFIG_DIR%\subagents-feed</c> when the variable is set and non-empty, otherwise
    /// <c>%USERPROFILE%\.claude\subagents-feed</c>.
    /// </summary>
    internal static string SubagentsFeedRoot() => Path.Combine(ConfigRoot(), "subagents-feed");

    /// <summary>
    /// Where the Codex plugin keeps the records of its runs: <c>plugins\data\codex-openai-codex\state</c>
    /// under <c>%CLAUDE_CONFIG_DIR%</c> when the variable is set and non-empty, otherwise under
    /// <c>%USERPROFILE%\.claude</c>.
    /// </summary>
    internal static string CodexStateRoot() => Path.Combine(ConfigRoot(), "plugins", "data", "codex-openai-codex", "state");

    /// <summary>
    /// The log of Codex launches: <c>%USERPROFILE%\.claude\logs\codex-companion-audit.jsonl</c>.
    /// Its writer knows no <c>%CLAUDE_CONFIG_DIR%</c>.
    /// </summary>
    internal static string CodexLaunchLog() => Path.Combine(HomeFolder(".claude"), "logs", "codex-companion-audit.jsonl");

    /// <summary>
    /// Codex's own conversations: <c>%CODEX_HOME%\sessions</c> when the variable is set and
    /// non-empty, otherwise <c>%USERPROFILE%\.codex\sessions</c>.
    /// </summary>
    internal static string CodexConversationsRoot() => Path.Combine(RootFrom(CodexHomeVariable, ".codex"), "sessions");

    // Claude Code's configuration directory: %CLAUDE_CONFIG_DIR%, else %USERPROFILE%\.claude.
    private static string ConfigRoot() => RootFrom(ConfigDirVariable, ".claude");

    private static string RootFrom(string variable, string homeFolder)
    {
        string? folder = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(folder) ? HomeFolder(homeFolder) : folder.Trim();
    }

    private static string HomeFolder(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name);
}
