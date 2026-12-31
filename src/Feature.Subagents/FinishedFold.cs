using System;
using System.Collections.Generic;
using System.Linq;

namespace Feature.Subagents;

/// <summary>
/// Which sessions show their finished agents. They are folded away behind one line until that
/// line is clicked, and a session once opened stays open while its agents come and go, until it
/// is clicked again. Kept in memory only: a new start of the program has all of them folded.
/// </summary>
public sealed class FinishedFold
{
    private readonly HashSet<string> _opened = new(StringComparer.Ordinal);

    /// <summary>Whether the session of this feed name (<see cref="BoardGroup.SessionName"/>) shows its finished agents; false until <see cref="Toggle"/> opened it.</summary>
    public bool IsOpen(string sessionName) => _opened.Contains(sessionName);

    /// <summary>Opens the session's finished agents when they are folded, folds them when they are open.</summary>
    public void Toggle(string sessionName)
    {
        if (!_opened.Remove(sessionName))
        {
            _opened.Add(sessionName);
        }
    }

    /// <summary>
    /// What to draw under the session's title, top to bottom: its running agents; then, when it
    /// has finished ones, a null for the line that stands for them
    /// (<see cref="BoardText.FinishedCount"/>); then those agents themselves when the session is
    /// open. Throws <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public IReadOnlyList<BoardRow?> Lines(BoardGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        var lines = new List<BoardRow?>(group.Rows.Count + 1);
        lines.AddRange(group.Rows.Where(r => r.Agent.IsLive));
        if (lines.Count < group.Rows.Count)
        {
            lines.Add(null);
            if (IsOpen(group.SessionName))
            {
                lines.AddRange(group.Rows.Where(r => !r.Agent.IsLive));
            }
        }

        return lines;
    }
}
