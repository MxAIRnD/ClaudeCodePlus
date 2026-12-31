using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Feature.Subagents.Tests;

/// <summary>
/// A fresh folder per test under
/// %TEMP%\ClaudeCodePlus.Tests\Feature.Subagents.Tests\&lt;test&gt;-&lt;8 hex&gt;, never deleted
/// (agreed behavior on this machine).
/// </summary>
internal static class TestFolder
{
    internal static string Create([CallerMemberName] string testName = "")
    {
        string folder = Path.Combine(Path.GetTempPath(), "ClaudeCodePlus.Tests", "Feature.Subagents.Tests", testName + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        return folder;
    }
}
