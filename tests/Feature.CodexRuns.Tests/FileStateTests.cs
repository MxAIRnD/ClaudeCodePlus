using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Feature.CodexRuns;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>Files that are missing, broken, held or changed by others, and that none is changed by the reading.</summary>
public sealed class FileStateTests
{
    [Fact]
    public void Without_places_there_are_no_runs()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());

        Assert.Empty(CodexFixture.Reader(new CodexRunsOptions()).Read(fx.Now));
        Assert.Empty(CodexFixture.Reader(new CodexRunsOptions { LaunchLog = fx.LaunchLog, ConversationsRoot = fx.ConversationsRoot }).Read(fx.Now));
    }

    [Fact]
    public void With_the_records_alone_a_run_has_no_title_model_effort_or_tokens()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job(thread: CodexFixture.Thread, summary: "Fixed."));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));

        CodexRun run = Assert.Single(CodexFixture.Reader(new CodexRunsOptions { StateRoot = fx.StateRoot }).Read(fx.Now));

        long end = CodexFixture.Ms(fx.Start.AddMinutes(10));
        Assert.Equal(
            new CodexRun("task-1", CodexFixture.Session, CodexFixture.Folder, "Codex Task", null, null, CodexRunStatus.Completed,
                CodexFixture.Ms(fx.Start), end, end, 0, string.Empty, "Fixed."),
            run);
    }

    [Fact]
    public void Folders_that_are_missing_read_as_empty_until_they_are_there()
    {
        var fx = CodexFixture.Create();
        ICodexRuns runs = fx.Reader();
        Assert.Empty(runs.Read(fx.Now));

        fx.WriteJobs(fx.Job());

        Assert.Single(runs.Read(fx.Now.AddMinutes(1)));
    }

    [Fact]
    public void A_folder_without_records_and_a_file_among_the_folders_are_passed_over()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job());
        Directory.CreateDirectory(Path.Combine(fx.StateRoot, "empty-0a1b"));
        Directory.CreateDirectory(Path.Combine(fx.StateRoot, "folder-2c3d", "state.json"));
        fx.Write(Path.Combine(fx.StateRoot, "state.json"), CodexFixture.State(fx.Job("task-stray")));

        Assert.Equal("task-1", fx.ReadSingle().Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n")]
    [InlineData("""{"version":1,"config":{},"jobs":[{"id":"task-2","status":"comp""")]
    [InlineData("[]")]
    [InlineData("7")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"jobs":null}""")]
    [InlineData("""{"jobs":{"id":"task-2"}}""")]
    [InlineData("""{"jobs":"task-2"}""")]
    public void A_records_file_that_tells_nothing_costs_only_its_own_runs(string text)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"));
        fx.WriteState(text, "broken-2c3d");

        Assert.Equal("task-1", fx.ReadSingle().Id);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("status")]
    public void A_job_without_an_id_or_a_status_is_no_run(string field)
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> missing = fx.Job("task-2");
        missing.Remove(field);
        Dictionary<string, object?> empty = fx.Job("task-3");
        empty[field] = null;
        Dictionary<string, object?> wrong = fx.Job("task-4");
        wrong[field] = 7;
        fx.WriteJobs(missing, empty, wrong, fx.Job("task-1"));

        Assert.Equal("task-1", fx.ReadSingle().Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(7)]
    [InlineData("yesterday")]
    public void A_job_without_a_time_is_no_run(object? time)
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> job = fx.Job("task-2");
        foreach (string field in new[] { "createdAt", "startedAt", "completedAt", "updatedAt" }) job[field] = time;
        fx.WriteJobs(job, fx.Job("task-1"));

        Assert.Equal("task-1", fx.ReadSingle().Id);
    }

    [Fact]
    public void Fields_of_a_wrong_type_cost_only_what_they_would_have_told()
    {
        var fx = CodexFixture.Create();
        Dictionary<string, object?> job = fx.Job("task-2");
        foreach (string field in new[] { "pid", "workspaceRoot", "sessionId", "logFile", "threadId", "summary", "errorMessage" }) job[field] = new[] { 7 };
        fx.WriteJobs(7, null, "task", new[] { 1 }, job, fx.Job("task-1"));

        IReadOnlyList<CodexRun> runs = fx.Reader().Read(fx.Now);

        Assert.Equal(new[] { "task-1", "task-2" }, runs.Select(r => r.Id).Order());
        CodexRun run = CodexFixture.ById(runs, "task-2");
        Assert.Equal(CodexRunStatus.Completed, run.Status);
        Assert.Null(run.SessionId);
        Assert.Equal(string.Empty, run.Folder);
        Assert.Equal(string.Empty, run.Result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{"version":1,"config":{},"jobs":[{"id":"task-1","status":"comp""")]
    public void Records_written_by_half_keep_their_last_good_reading_until_they_are_whole(string half)
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1", summary: "First."));
        ICodexRuns runs = fx.Reader();
        CodexRun before = Assert.Single(runs.Read(fx.Now));

        fx.WriteState(half);
        Assert.Equal(before, Assert.Single(runs.Read(fx.Now)));
        Assert.Equal(before, Assert.Single(runs.Read(fx.Now.AddSeconds(1))));

        fx.WriteJobs(fx.Job("task-1", summary: "First."), fx.Job("task-2", summary: "Second."));
        Assert.Equal(2, runs.Read(fx.Now).Count);
    }

    [Fact]
    public void Records_held_by_another_keep_their_last_good_reading_and_are_read_when_they_are_free()
    {
        var fx = CodexFixture.Create();
        fx.WriteJobs(fx.Job("task-1"));
        ICodexRuns runs = fx.Reader();
        runs.Read(fx.Now);
        string file = fx.WriteJobs(fx.Job("task-1"), fx.Job("task-2"));

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal("task-1", Assert.Single(runs.Read(fx.Now)).Id);
        }

        Assert.Equal(2, runs.Read(fx.Now).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Records_that_are_gone_take_their_runs_with_them_until_they_are_back(bool isWholeFolder)
    {
        var fx = CodexFixture.Create();
        fx.WriteState(CodexFixture.State(fx.Job("task-other")), "other-2c3d");
        string file = fx.WriteJobs(fx.Job("task-1", summary: "Fixed."));
        string moved = isWholeFolder ? Path.GetDirectoryName(file)! : file;
        string away = Path.Combine(fx.Root, "away");
        ICodexRuns runs = fx.Reader();
        CodexRun before = CodexFixture.ById(runs.Read(fx.Now), "task-1");

        Directory.Move(moved, away);
        Assert.Equal("task-other", Assert.Single(runs.Read(fx.Now)).Id);

        // Back with the same size and write time.
        Directory.Move(away, moved);
        Assert.Equal(before, CodexFixture.ById(runs.Read(fx.Now), "task-1"));
    }

    [Fact]
    public void What_was_read_of_files_held_by_another_stays_until_they_are_free()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        string conversation = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(10_000)));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, childPid: Environment.ProcessId));
        fx.WriteJobs(fx.RunningJob(log: log, thread: CodexFixture.Thread));
        ICodexRuns runs = fx.Reader();
        runs.Read(fx.Now);
        fx.Append(log, fx.LogLine("Editing 2 files."));
        fx.Append(conversation, CodexFixture.Lines(CodexFixture.TokenCount(20_000)));
        fx.AppendLaunches(CodexFixture.Launch(fx.Start.AddHours(1)));

        using (new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(conversation, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(fx.LaunchLog, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            CodexRun held = Assert.Single(runs.Read(fx.Now));
            Assert.Equal("Fix the login", held.Title);
            Assert.Equal(10_000, held.Tokens);
            Assert.Equal("Turn started.", held.Activity);
        }

        CodexRun free = Assert.Single(runs.Read(fx.Now.AddSeconds(1)));
        Assert.Equal(20_000, free.Tokens);
        Assert.Equal("Editing 2 files.", free.Activity);
    }

    [Fact]
    public void Files_held_by_another_cost_only_what_they_would_have_told()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        string conversation = fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, childPid: Environment.ProcessId));
        fx.WriteJobs(fx.RunningJob(log: log, thread: CodexFixture.Thread));
        ICodexRuns runs = fx.Reader();

        using (new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(conversation, FileMode.Open, FileAccess.Read, FileShare.None))
        using (new FileStream(fx.LaunchLog, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            CodexRun held = Assert.Single(runs.Read(fx.Now));
            Assert.Equal(CodexRunStatus.Running, held.Status);
            Assert.Equal(ICodexRuns.UntitledRun, held.Title);
            Assert.Equal(0, held.Tokens);
            Assert.Equal(string.Empty, held.Activity);
        }

        CodexRun free = Assert.Single(runs.Read(fx.Now.AddMinutes(1)));
        Assert.Equal("Fix the login", free.Title);
        Assert.Equal(84_200, free.Tokens);
        Assert.Equal("Turn started.", free.Activity);
    }

    [Fact]
    public void Reading_changes_no_file()
    {
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started."));
        fx.WriteJobs(fx.RunningJob("task-1", log: log, thread: CodexFixture.Thread), fx.Job("task-2", "running"), fx.Job("task-3"));
        fx.WriteState("""{"version":1,"jobs":[""", "broken-2c3d");
        fx.WriteLaunches(CodexFixture.Launch(fx.Start, childPid: Environment.ProcessId));
        fx.WriteConversation(CodexFixture.Lines(CodexFixture.TokenCount(84_200)));
        string[] before = Snapshot(fx.Root);

        ICodexRuns runs = fx.Reader();
        Assert.Equal(3, runs.Read(fx.Now).Count);
        runs.Read(fx.Now.AddDays(3));

        Assert.Equal(before, Snapshot(fx.Root));
    }

    [Fact]
    public async Task Others_can_write_replace_and_move_the_files_while_they_are_read()
    {
        // A run that runs, so that every one of its files is read again after each change.
        var fx = CodexFixture.CreateLive();
        string log = fx.WriteLog(fx.LogLine("Turn started.") + fx.LogBlock("Assistant message", new string('x', 70_000)));
        string state = fx.WriteJobs(fx.RunningJob(thread: CodexFixture.Thread, log: log));
        fx.WriteLaunches(Enumerable.Range(1, 100).Select(i => CodexFixture.Launch(fx.Start.AddHours(-i))).ToArray());
        string conversation = fx.WriteConversation(CodexFixture.Filler(70_000));
        ICodexRuns runs = fx.Reader();
        bool isDone = false;
        int readings = 0;
        Task reading = Task.Run(() =>
        {
            while (!Volatile.Read(ref isDone))
            {
                runs.Read(fx.Now);
                readings++;
            }
        });

        Exception? writing = Record.Exception(() =>
        {
            for (int i = 0; i < 60; i++)
            {
                foreach (string file in new[] { state, fx.LaunchLog, log, conversation })
                {
                    string text = File.ReadAllText(file);
                    File.AppendAllText(file, "\n");
                    File.WriteAllText(file, text);
                    File.Move(file, file + ".moved", overwrite: true);
                    File.WriteAllText(file, text);
                }
            }
        });
        Volatile.Write(ref isDone, true);

        Assert.Null(writing);
        Assert.Null(await Record.ExceptionAsync(() => reading));
        Assert.True(readings > 10, $"Only {readings} readings.");
    }

    private static string[] Snapshot(string root) => Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
        .Select(path => Directory.Exists(path)
            ? path
            : $"{path} {File.GetLastWriteTimeUtc(path).Ticks} {File.GetAttributes(path)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}")
        .Order(StringComparer.Ordinal)
        .ToArray();
}
