using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Feature.CodexRuns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>
/// One synthetic tree per test under %TEMP%\ClaudeCodePlus.Tests\Feature.CodexRuns.Tests\
/// &lt;test&gt;-&lt;8 hex&gt;: the plugin's state folder, a launch log, run logs and Codex's folder of
/// conversations, all with made-up content. Never deleted (agreed behavior on this machine).
/// </summary>
internal sealed class CodexFixture
{
    public const string Folder = @"C:\Projects\demo";
    public const string Session = "0d62bd69-e8f3-4a8b-8d39-b6d195acea5f";
    public const string Thread = "019b7e00-1111-7222-8333-444455556666";

    private int _writes;

    private CodexFixture(string root, DateTime start)
    {
        Root = root;
        Start = start;
        Directory.CreateDirectory(root);
    }

    public string Root { get; }

    /// <summary>When the runs of this test were created, unless a test says otherwise.</summary>
    public DateTime Start { get; }

    /// <summary>The moment of the reading: twenty minutes after <see cref="Start"/>.</summary>
    public DateTime Now => Start.AddMinutes(20);

    public string StateRoot => Path.Combine(Root, "state");

    public string LaunchLog => Path.Combine(Root, "logs", "codex-companion-audit.jsonl");

    public string ConversationsRoot => Path.Combine(Root, "sessions");

    public static CodexFixture Create([CallerMemberName] string testName = "") =>
        New(testName, new DateTime(2027, 1, 2, 9, 30, 0, DateTimeKind.Utc));

    /// <summary>The same with runs created at this moment, for records that name a living process.</summary>
    public static CodexFixture CreateLive([CallerMemberName] string testName = "")
    {
        DateTime now = DateTime.UtcNow;
        return New(testName, now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMillisecond)));
    }

    private static CodexFixture New(string testName, DateTime start) =>
        new(Path.Combine(Path.GetTempPath(), "ClaudeCodePlus.Tests", "Feature.CodexRuns.Tests", testName + "-" + Guid.NewGuid().ToString("N")[..8]), start);

    public CodexRunsOptions Options() => new() { StateRoot = StateRoot, LaunchLog = LaunchLog, ConversationsRoot = ConversationsRoot };

    /// <summary>Obtains the reader the way a consumer does: through <see cref="CodexRunsServices.AddCodexRuns"/>.</summary>
    public static ICodexRuns Reader(CodexRunsOptions options) =>
        new ServiceCollection().AddCodexRuns(options).BuildServiceProvider().GetRequiredService<ICodexRuns>();

    public ICodexRuns Reader() => Reader(Options());

    /// <summary>The only run a first reading gives.</summary>
    public CodexRun ReadSingle() => Assert.Single(Reader().Read(Now));

    public static CodexRun ById(IReadOnlyList<CodexRun> runs, string id) => Assert.Single(runs, r => r.Id == id);

    public static string Iso(DateTime at) => at.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    public static long Ms(DateTime at) => new DateTimeOffset(at).ToUnixTimeMilliseconds();

    /// <summary>A job of a records file. An ended one ended ten minutes after it was created.</summary>
    public Dictionary<string, object?> Job(
        string id = "task-1", string status = "completed", DateTime? created = null, DateTime? completed = null, int? pid = null,
        string? folder = Folder, string? log = null, string? thread = null, string? summary = null, string? error = null)
    {
        DateTime start = created ?? Start;
        DateTime? end = completed ?? (status is "queued" or "running" ? null : start.AddMinutes(10));
        return new Dictionary<string, object?>
        {
            ["id"] = id,
            ["status"] = status,
            ["createdAt"] = Iso(start),
            ["startedAt"] = Iso(start),
            ["completedAt"] = end is null ? null : Iso(end.Value),
            ["updatedAt"] = Iso(end ?? start),
            ["pid"] = pid,
            ["workspaceRoot"] = folder,
            ["sessionId"] = Session,
            ["logFile"] = log,
            ["threadId"] = thread,
            ["summary"] = summary,
            ["errorMessage"] = error,
        };
    }

    /// <summary>A job that runs in this process.</summary>
    public Dictionary<string, object?> RunningJob(
        string id = "task-1", DateTime? created = null, string? log = null, string? thread = null, string? summary = null) =>
        Job(id, "running", created, pid: Environment.ProcessId, log: log, thread: thread, summary: summary);

    public static string State(params object?[] jobs) => JsonSerializer.Serialize(new { version = 1, config = new { made = "up" }, jobs });

    public string WriteJobs(params object?[] jobs) => WriteState(State(jobs));

    public string WriteState(string text, string project = "demo-0a1b2c3d4e5f6071", DateTime? at = null) =>
        Write(Path.Combine(StateRoot, project, "state.json"), text, at);

    /// <summary>A line of the launch log.</summary>
    public static string Launch(
        DateTime at, string? prompt = "270102_093000_fix-the-login.md", string? model = "gpt-6.3-astra", string? effort = "xhigh",
        string cwd = Folder, string? folderArgument = null, int childPid = 4_004, string happened = "launch", string? text = null,
        bool isBackground = false)
    {
        var args = new List<string> { "task" };
        if (prompt is not null) args.AddRange(new[] { "--prompt-file", @"C:\Prompts\" + prompt });
        if (model is not null) args.AddRange(new[] { "--model", model });
        if (effort is not null) args.AddRange(new[] { "--effort", effort });
        if (folderArgument is not null) args.AddRange(new[] { "--cwd", folderArgument });
        if (isBackground) args.Add("--background");
        if (text is not null) args.Add(text);
        return JsonSerializer.Serialize(new { ts = Iso(at), @event = happened, childPid, cwd, args });
    }

    public string WriteLaunches(params string[] lines) => Write(LaunchLog, Lines(lines));

    public void AppendLaunches(params string[] lines) => Append(LaunchLog, Lines(lines));

    /// <summary>Writes a run's own log and returns its path, for <c>logFile</c>.</summary>
    public string WriteLog(string text, DateTime? at = null, string name = "task-1.log") =>
        Write(Path.Combine(StateRoot, "demo-0a1b2c3d4e5f6071", "jobs", name), text, at);

    public string LogLine(string what) => $"[{Iso(Start.AddMinutes(1))}] {what}\n";

    /// <summary>A block as the plugin writes it: an empty line, the title line, the text.</summary>
    public string LogBlock(string title, string text) => $"\n[{Iso(Start.AddMinutes(1))}] {title}\n{text}\n";

    public string WriteConversation(string text, string thread = Thread, DateTime? at = null, string day = @"2027\01\02", string extension = ".jsonl") =>
        Write(Path.Combine(ConversationsRoot, day, $"rollout-2027-01-02T10-30-00-{thread}{extension}"), text, at);

    /// <summary>
    /// A token_count line without its line end: the latest request's figure, and the totals' one.
    /// Written a minute after the fixed start of <see cref="Create"/> unless a test says otherwise.
    /// </summary>
    public static string TokenCount(long tokens, long total = 9_000_000, DateTime? at = null) => JsonSerializer.Serialize(new
    {
        timestamp = at is null ? "2027-01-02T09:31:00.000Z" : Iso(at.Value),
        type = "event_msg",
        payload = new
        {
            type = "token_count",
            info = new
            {
                total_token_usage = new { input_tokens = total - 7, output_tokens = 7, total_tokens = total },
                last_token_usage = new { input_tokens = tokens - 5, output_tokens = 5, total_tokens = tokens },
                model_context_window = 272_000,
            },
            rate_limits = new { primary = new { used_percent = 12.5 } },
        },
    });

    /// <summary>A line that is no token count, exactly <paramref name="length"/> bytes long with its line end.</summary>
    public static string Filler(int length)
    {
        const string Head = """{"type":"response_item","payload":{"type":"message","text":" """;
        const string Tail = "\"}}\n";
        return Head + new string('x', length - Head.Length - Tail.Length) + Tail;
    }

    public static string Lines(params string[] lines) => string.Concat(lines.Select(l => l + "\n"));

    /// <summary>
    /// Writes a file and sets its write time, each time a second later than the one before unless
    /// a test names the time, so that no change is missed for the coarseness of the clock.
    /// </summary>
    public string Write(string path, string text, DateTime? at = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return Stamp(path, at);
    }

    public string Append(string path, string text, DateTime? at = null)
    {
        File.AppendAllText(path, text);
        return Stamp(path, at);
    }

    private string Stamp(string path, DateTime? at)
    {
        File.SetLastWriteTimeUtc(path, at ?? Start.AddSeconds(++_writes));
        return path;
    }
}
