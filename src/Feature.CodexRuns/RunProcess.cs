using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Feature.CodexRuns;

/// <summary>Whether the process a record names is still that run's.</summary>
internal static class RunProcess
{
    // The record is written by the process itself, or right after it was started.
    private static readonly TimeSpan StartTolerance = TimeSpan.FromMinutes(1);

    /// <summary>
    /// True while the process <paramref name="id"/> runs and began before the run did, or about
    /// then. False for null, when there is no such process, and when it began later: Windows gives
    /// a dead process's number to a new one. One that Windows tells nothing about counts as the run's.
    /// </summary>
    internal static bool IsThere(int? id, long startedAtMs)
    {
        if (id is not int number)
        {
            return false;
        }

        try
        {
            using Process process = Process.GetProcessById(number);
            return !process.HasExited
                && process.StartTime.ToUniversalTime() <= DateTimeOffset.FromUnixTimeMilliseconds(startedAtMs).UtcDateTime + StartTolerance;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return true;
        }
    }
}
