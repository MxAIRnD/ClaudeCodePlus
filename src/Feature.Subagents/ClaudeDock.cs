using System;
using System.Drawing;

namespace Feature.Subagents;

/// <summary>Where the strip sits at Claude's window.</summary>
/// <param name="Bounds">The strip's bounds, screen pixels, the part under Claude's window included.</param>
/// <param name="Tuck">How many pixels of its width lie under Claude's window.</param>
/// <param name="IsInFront">Whether the strip goes right in front of the window; else right behind it.</param>
internal readonly record struct ClaudeSeat(Rectangle Bounds, int Tuck, bool IsInFront);

/// <summary>
/// The strip's tie to the Claude app's main window: finds it, asks it for room when the strip
/// does not fit beside it (<see cref="ClaudeStrip.MakeRoom"/>), says where the strip sits
/// (<see cref="Look"/>) and gives the room back (<see cref="Leave"/>). A window the user is
/// moving or resizing is only followed; it is asked for room when it is let go.
/// </summary>
internal sealed class ClaudeDock : IDisposable
{
    // How far the strip reaches under a window that is not maximized, pixels at 96 dpi: the window's
    // rounded corners then show the strip and not what is behind both.
    private const int TuckWidth = 12;

    private readonly ClaudeWindow _claude = new();
    private Request? _asked;
    private ClaudeRoom? _roomWhenAsked;
    private Rectangle? _returningFrom;

    /// <summary>Creates it with what the window had given up when the program ended without giving it back (null: nothing).</summary>
    public ClaudeDock(ClaudeRoom? room) => Room = room;

    /// <summary>Claude's window changed: time for another <see cref="Look"/>.</summary>
    public event Action? Changed
    {
        add => _claude.Changed += value;
        remove => _claude.Changed -= value;
    }

    /// <summary>What the window has given up for the strip; null for nothing. A maximized window's part is not counted here: that one's own size is known without it.</summary>
    public ClaudeRoom? Room { get; private set; }

    /// <summary>Whether the user is moving or resizing the window at this moment.</summary>
    public bool IsMoving => _claude.IsMoving;

    /// <summary>
    /// Where a strip of the kept width (<see cref="WindowSettings.DockWidth"/>) sits now, after
    /// asking the window for room when it takes some; null while there is no window to sit at
    /// (<see cref="ClaudeWindow.Read"/>). The answer to a request comes as another
    /// <see cref="Changed"/>. A request the window did not follow is not repeated until
    /// something else changes.
    /// </summary>
    public ClaudeSeat? Look(WindowMode mode, int? keptWidth)
    {
        IntPtr window = _claude.Search();
        if (window != _claude.Followed)
        {
            if (_claude.IsThere)
            {
                Leave(mode);
                _returningFrom = null;
            }

            _claude.Follow(window);
            _asked = null;
        }

        if (_claude.Read() is not ClaudeView seen)
        {
            _asked = null;
            return null;
        }

        // Its own width is on its way back to it: what it has now is not its own.
        _returningFrom = seen.Frame == _returningFrom ? _returningFrom : null;
        int width = DockStrip.Width(keptWidth, seen.Dpi, seen.MonitorWidth);
        var request = new Request(seen.Frame, seen.WorkArea, width);
        if (!seen.IsLeftAlone && request != _asked && _returningFrom is null)
        {
            // While the last request is still on its way the window has given up what it had before that.
            _roomWhenAsked = seen.Frame == _asked?.From ? _roomWhenAsked : Room;
            (Rectangle frame, Room) = ClaudeStrip.MakeRoom(mode, seen.Frame, seen.IsMaximized, _roomWhenAsked, seen.WorkArea, width, ClaudeStrip.MinClaudeWidth * seen.Dpi / 96);
            _asked = null;
            if (frame != seen.Frame)
            {
                _asked = request;
                _claude.SetFrame(frame);
            }
        }

        // A maximized window has no rounded corners and no edge to resize it by, but shows a pale line where its border is: the strip covers it.
        int tuck = seen.IsMaximized ? 0 : TuckWidth * seen.Dpi / 96;
        Rectangle strip = ClaudeStrip.Beside(mode, seen.Frame, width);
        var bounds = new Rectangle(mode == WindowMode.DockClaudeRight ? strip.Left - tuck : strip.Left, strip.Top, strip.Width + tuck, strip.Height);
        return new ClaudeSeat(bounds, tuck, seen.IsMaximized);
    }

    /// <summary>Moves the strip there; never activates it.</summary>
    public void Seat(IntPtr strip, ClaudeSeat seat) => _claude.Seat(strip, seat.Bounds, seat.IsInFront);

    /// <summary>
    /// Brings the window up to a strip that has just come to the front, so that the two stay next
    /// to each other in the order of windows, the strip in front or behind as it sits.
    /// </summary>
    public void BringUp(IntPtr strip, bool isInFront) => _claude.BringUp(strip, isInFront);

    /// <summary>
    /// Gives the window its own width back and stops following it: at once when it is on the
    /// screen; when it is minimized, hidden or maximized, for the time it is restored too. What a
    /// closed or full-screen window had given up, or one that is just changing its size, stays in
    /// <see cref="Room"/>: it counts again when the strip is back at a window of just that width.
    /// </summary>
    public void Leave(WindowMode mode)
    {
        ClaudeView? seen = _claude.Read();
        // A request still on its way is overtaken: the window's place goes out once more after it.
        bool isAsked = _asked is not null && seen?.Frame == _asked?.From;
        ClaudeRoom? given = isAsked ? _roomWhenAsked : Room;
        bool isLeftAlone = seen is { IsMaximized: false, IsLeftAlone: true };
        bool isRestored = seen is { IsMaximized: false };
        if (given is null || (!isLeftAlone && (isRestored || _claude.WidenRestoredPlace(mode, given.Own - given.Left))))
        {
            Room = null;
        }

        if (seen is ClaudeView view && !isLeftAlone)
        {
            Rectangle own = ClaudeStrip.GiveBack(mode, view.Frame, view.IsMaximized, given, view.WorkArea);
            _returningFrom = own != view.Frame ? view.Frame : null;
            if (isAsked || own != view.Frame)
            {
                _claude.SetFrame(own);
            }
        }

        _claude.Follow(IntPtr.Zero);
        _asked = null;
    }

    /// <inheritdoc/>
    public void Dispose() => _claude.Dispose();

    // What the window was last asked for room with: its place then, the work area and the strip's width.
    private readonly record struct Request(Rectangle From, Rectangle WorkArea, int Width);
}
