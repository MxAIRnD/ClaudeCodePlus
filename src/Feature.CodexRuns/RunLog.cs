using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Feature.CodexRuns;

/// <summary>
/// A run's own log: <c>[time] what happened</c> lines, and blocks of an empty line, a
/// <c>[time] title</c> line and the block's text (a whole message, the final output).
/// </summary>
internal static partial class RunLog
{
    private const int StampLength = 24; // 2027-01-02T09:30:00.000Z

    /// <summary>
    /// What the run did last: the last line of the log that carries a time and is not a block's
    /// title, without the time. A command is told by its program's file name, as its whole line is
    /// mostly the path of a shell. Empty when there is no such line.
    /// </summary>
    internal static string LastAction(Stream log)
    {
        string? candidate = null;
        TailLines.Visit(log, 0, line =>
        {
            if (candidate is null)
            {
                candidate = Message(line);
                return false;
            }

            if (!line.IsEmpty)
            {
                return true;
            }

            // An empty line above: that was a block's title. What happened stands before the block.
            candidate = null;
            return false;
        });
        return Words.FirstLine(Shorten(candidate ?? string.Empty));
    }

    private static string? Message(ReadOnlySpan<byte> line) =>
        line.Length > StampLength + 3
        && line[0] == '['
        && line[StampLength + 1] == ']'
        && Json.TimeMs(Encoding.UTF8.GetString(line.Slice(1, StampLength))) is not null
            ? Encoding.UTF8.GetString(line[(StampLength + 3)..])
            : null;

    private static string Shorten(string message)
    {
        Match command = CommandLine().Match(message);
        if (!command.Success)
        {
            return message;
        }

        string program = command.Groups[2].Value;
        return command.Groups[1].Value + program[(program.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
    }

    // Running command: "C:\\...\\powershell.exe" -Command "..."      Command completed: git status (exit 0)
    [GeneratedRegex("""^((?:Running command|Command \w+): )"?((?<=")[^"]+|[^"\s]+)""")]
    private static partial Regex CommandLine();
}
