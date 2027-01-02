using System;
using System.Diagnostics;

namespace Feature.CodexRuns.Tests;

/// <summary>A second living process, without a window: it waits for a line of input and ends when that is closed.</summary>
internal sealed class WaitingProcess : IDisposable
{
    private readonly Process _process;

    public WaitingProcess()
    {
        _process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c set /p line=")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!;
        Id = _process.Id;
        StartedUtc = _process.StartTime.ToUniversalTime();
    }

    public int Id { get; }

    public DateTime StartedUtc { get; }

    public void End()
    {
        _process.StandardInput.Close();
        if (!_process.WaitForExit(30_000)) throw new TimeoutException("The waiting process did not end.");
    }

    public void Dispose()
    {
        if (!_process.HasExited) End();
        _process.Dispose();
    }
}
