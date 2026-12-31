using System;
using System.Collections.Generic;
using System.Drawing;

namespace Feature.Subagents;

/// <summary>One of the Claude app's own windows on the desktop.</summary>
/// <param name="Handle">The window.</param>
/// <param name="Title">Its title.</param>
public readonly record struct ClaudeTopWindow(IntPtr Handle, string Title);

/// <summary>
/// The width Claude's window gave up so that the strip has room beside it: what is needed to
/// give it back. Both are the window's visible width in screen pixels.
/// </summary>
/// <param name="Own">The width it had of its own.</param>
/// <param name="Left">The width that was left to it. A window of another width (<see cref="ClaudeStrip.SameWidth"/>) was resized since, by the user or the app: that width is its own then.</param>
public sealed record ClaudeRoom(int Own, int Left);

/// <summary>
/// The strip beside the Claude app's window: which of the app's windows it goes to, where it
/// sits, and how much of its width that window gives up when there is no room beside it. Pure;
/// reading and asking the window is <see cref="ClaudeWindow"/>'s part. The modes are
/// <see cref="WindowMode.DockClaudeRight"/> and <see cref="WindowMode.DockClaudeLeft"/>: any
/// other throws <see cref="ArgumentOutOfRangeException"/>. Rectangles are what one sees of the
/// window, in screen pixels, without the invisible border Windows adds to it.
/// </summary>
public static class ClaudeStrip
{
    /// <summary>
    /// The narrowest a window is asked to get, in pixels at 96 dpi: a little above the app's own
    /// limit of 600 (checked on 20.10192.1, 2026-12-31). With still less room the strip leaves
    /// the screen instead.
    /// </summary>
    public const int MinClaudeWidth = 640;

    /// <summary>
    /// How many pixels a width may differ and still count as the one that was left to the window:
    /// its visible bounds are reckoned at times, and can then be a pixel off at either side.
    /// </summary>
    public const int SameWidth = 2;

    private const string AppName = "Claude";

    /// <summary>
    /// The window the strip goes to, <see cref="IntPtr.Zero"/> when <paramref name="windows"/>
    /// (the topmost first) is empty: the app's main window, told by its title ("Claude", or
    /// "&lt;session&gt; — Claude", the dash long or short; a session opened in a window of its own
    /// has the session's title alone). Of several the one already <paramref name="followed"/>, else the topmost, which is
    /// the one used last. With no main window among them, the followed one or the topmost: the
    /// strip is not lost when an update changes the title. Throws
    /// <see cref="ArgumentNullException"/> for a null list.
    /// </summary>
    public static IntPtr Choose(IReadOnlyList<ClaudeTopWindow> windows, IntPtr followed)
    {
        ArgumentNullException.ThrowIfNull(windows);
        IntPtr main = IntPtr.Zero;
        IntPtr other = IntPtr.Zero;
        foreach (ClaudeTopWindow window in windows)
        {
            if (IsMain(window.Title))
            {
                if (window.Handle == followed)
                {
                    return followed;
                }

                main = main == IntPtr.Zero ? window.Handle : main;
            }
            else if (other == IntPtr.Zero || window.Handle == followed)
            {
                other = window.Handle;
            }
        }

        return main != IntPtr.Zero ? main : other;
    }

    /// <summary>Whether a window of the app with this title is a main window (see <see cref="Choose"/>). False for null.</summary>
    public static bool IsMain(string? title) =>
        title is not null && (title == AppName || title.EndsWith(" — " + AppName, StringComparison.Ordinal) || title.EndsWith(" - " + AppName, StringComparison.Ordinal));

    /// <summary>The strip of <paramref name="width"/> pixels that touches the window <paramref name="claude"/> at the mode's side, as tall as it.</summary>
    public static Rectangle Beside(WindowMode mode, Rectangle claude, int width) =>
        IsRight(mode)
            ? new Rectangle(claude.Right, claude.Top, width, claude.Height)
            : new Rectangle(claude.Left - width, claude.Top, width, claude.Height);

    /// <summary>
    /// The place the window <paramref name="claude"/> should have so that a strip of
    /// <paramref name="width"/> pixels fits beside it inside <paramref name="workArea"/>, and
    /// what it then has given up (null: nothing). Its far edge never moves. A window with room
    /// beside it keeps, or gets back, its own width; one without gives up what is missing, but
    /// never gets narrower than <paramref name="minWidth"/>, and one narrower than that already
    /// is left as it is. A maximized window is as wide as the work area less the strip; what it
    /// had given up before, <paramref name="room"/>, belongs to its place when restored and
    /// comes back unchanged.
    /// </summary>
    public static (Rectangle Claude, ClaudeRoom? Room) MakeRoom(WindowMode mode, Rectangle claude, bool isMaximized, ClaudeRoom? room, Rectangle workArea, int width, int minWidth)
    {
        Rectangle own = GiveBack(mode, claude, isMaximized, room, workArea);
        int free = IsRight(mode) ? workArea.Right - own.Right : own.Left - workArea.Left;
        int left = free >= width ? own.Width : Math.Max(own.Width - (width - free), Math.Min(own.Width, minWidth));
        return (WithWidth(mode, own, left), isMaximized ? room : left == own.Width ? null : new ClaudeRoom(own.Width, left));
    }

    /// <summary>
    /// The place of the window <paramref name="claude"/> without a strip: its own width again
    /// when it still has the width that was left to it (<see cref="SameWidth"/>), wherever it was
    /// moved meanwhile, else as it is. A maximized window fills the work area's width.
    /// </summary>
    public static Rectangle GiveBack(WindowMode mode, Rectangle claude, bool isMaximized, ClaudeRoom? room, Rectangle workArea)
    {
        Rectangle place = isMaximized ? new Rectangle(workArea.Left, claude.Top, workArea.Width, claude.Height) : claude;
        bool isNarrowed = !isMaximized && room is not null && Math.Abs(claude.Width - room.Left) <= SameWidth;
        return WithWidth(mode, place, isNarrowed ? room!.Own : place.Width);
    }

    /// <summary>The window with another width: the edge away from the strip stays, the one beside it moves.</summary>
    public static Rectangle WithWidth(WindowMode mode, Rectangle claude, int width) =>
        IsRight(mode)
            ? new Rectangle(claude.Left, claude.Top, width, claude.Height)
            : new Rectangle(claude.Right - width, claude.Top, width, claude.Height);

    private static bool IsRight(WindowMode mode) => mode switch
    {
        WindowMode.DockClaudeRight => true,
        WindowMode.DockClaudeLeft => false,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only a window docked to Claude has a place beside it."),
    };
}
