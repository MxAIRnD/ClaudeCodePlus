using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Feature.Subagents;

/// <summary>What <see cref="ClaudeWindow"/> sees of the followed window.</summary>
/// <param name="Frame">Its visible bounds, screen pixels.</param>
/// <param name="WorkArea">The work area of the monitor it is on.</param>
/// <param name="MonitorWidth">That monitor's width.</param>
/// <param name="Dpi">The window's dpi.</param>
/// <param name="IsMaximized">Whether it is maximized.</param>
/// <param name="IsLeftAlone">Whether it is not to be asked for another size now: the user is moving or resizing it, or it is on its way into or out of full-screen or to its maximized size.</param>
internal readonly record struct ClaudeView(Rectangle Frame, Rectangle WorkArea, int MonitorWidth, int Dpi, bool IsMaximized, bool IsLeftAlone);

/// <summary>
/// The Claude app's main window as the strip docked to it needs it: found among the app's
/// windows (process name <c>claude</c>, see <see cref="ClaudeStrip.Choose"/>), its place read,
/// its changes reported as they happen (<see cref="Changed"/>, by WinEvents: nothing is loaded
/// into the app), and its width changed to make room. Every request to it is left for the app to
/// carry out when it gets to it, so that a busy Claude never holds this program up. Use it on
/// one thread, the UI thread.
/// </summary>
internal sealed class ClaudeWindow : IDisposable
{
    private const string ProcessName = "claude";
    private const string WindowClass = "Chrome_WidgetWin_1";

    private const uint EventForeground = 0x0003;
    private const uint EventMinimizeEnd = 0x0017;
    private const uint EventDestroy = 0x8001;
    private const uint EventHide = 0x8003;
    private const uint EventLocationChange = 0x800B;
    private const uint EventCloaked = 0x8017;
    private const uint EventUncloaked = 0x8018;
    private const int GwlStyle = -16;
    private const int GwlExStyle = -20;
    private const int WsCaption = 0x00C00000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint GwPrevious = 3;
    private const uint GwOwner = 4;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoSendChanging = 0x0400;
    private const uint SwpAsyncWindowPos = 0x4000;
    private const uint PlaceAsync = 0x0004;
    private const uint ShowHidden = 0;
    private const uint ShowMinimizedNoActivate = 7;
    private const uint ShowAsItIs = 8;
    private const int DwmExtendedFrameBounds = 9;
    private const int DwmCloaked = 14;
    private const uint GuiInMoveSize = 0x0002;
    private const uint MonitorNearest = 0x0002;
    private const int SmCxSizeFrame = 32;
    private const int SmCxPaddedBorder = 92;

    // How long the followed window is kept without looking for a better one, when it is not a main window.
    private const long SearchPauseMs = 900;

    // Held here for as long as the hooks are: Windows keeps no reference of its own.
    private readonly WinEventProc _onEvent;
    private readonly List<IntPtr> _hooks = new();

    // By dpi and whether maximized: the followed window's borders, as last seen.
    private readonly Dictionary<(uint Dpi, bool IsMaximized), Borders> _borders = new();
    private IntPtr _window;
    private uint _thread;
    private long _searchedAtMs;

    /// <summary>Creates it with no window followed yet.</summary>
    public ClaudeWindow() => _onEvent = OnEvent;

    /// <summary>The followed window moved, changed its size or state, came to the front, was hidden, shown or closed.</summary>
    public event Action? Changed;

    /// <summary>The followed window; <see cref="IntPtr.Zero"/> for none.</summary>
    public IntPtr Followed => _window;

    /// <summary>Whether there is a followed window that has not been closed.</summary>
    public bool IsThere => _window != IntPtr.Zero && IsWindow(_window);

    /// <summary>Whether the user is moving or resizing the followed window at this moment.</summary>
    public bool IsMoving
    {
        get
        {
            var gui = new GUITHREADINFO { cbSize = (uint)Marshal.SizeOf<GUITHREADINFO>() };
            return IsThere && GetGUIThreadInfo(_thread, ref gui) && (gui.flags & GuiInMoveSize) != 0;
        }
    }

    /// <summary>
    /// The window to follow: the followed one for as long as it is there, hidden or not, unless
    /// it is not a main window and one has turned up; else the one
    /// <see cref="ClaudeStrip.Choose"/> takes; <see cref="IntPtr.Zero"/> when the app shows none.
    /// </summary>
    public IntPtr Search()
    {
        long now = Environment.TickCount64;
        if (IsThere && (now - _searchedAtMs < SearchPauseMs || ClaudeStrip.IsMain(TitleOf(_window))))
        {
            return _window;
        }

        _searchedAtMs = now;
        IntPtr found = ClaudeStrip.Choose(TopWindows(), _window);
        return found == IntPtr.Zero && IsThere ? _window : found;
    }

    /// <summary>
    /// The followed window as it is now; null when there is nothing to sit beside: no window, or
    /// one that is hidden, minimized, full-screen or on another virtual desktop.
    /// </summary>
    public ClaudeView? Read()
    {
        if (_window == IntPtr.Zero || !IsWindowVisible(_window) || IsIconic(_window)
            || (DwmGetWindowAttribute(_window, DwmCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            || !ReadPlace(out Rectangle rect, out Rectangle frame))
        {
            return null;
        }

        var screen = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(_window, MonitorNearest), ref screen))
        {
            return null;
        }

        // Maximized, but not as high as the work area: on its way there.
        bool isMaximized = IsZoomed(_window);
        Rectangle workArea = screen.rcWork.ToRectangle();
        bool isGrowing = isMaximized && Math.Abs(frame.Height - workArea.Height) > 2;
        bool isWholeScreen = !isMaximized && rect.Contains(screen.rcMonitor.ToRectangle());
        if (isWholeScreen && !HasCaption(_window))
        {
            return null;
        }

        bool isLeftAlone = IsMoving || isGrowing || isWholeScreen || !HasCaption(_window);
        return new ClaudeView(frame, workArea, screen.rcMonitor.right - screen.rcMonitor.left, (int)GetDpiForWindow(_window), isMaximized, isLeftAlone);
    }

    /// <summary>
    /// Asks the window to take these visible bounds. It stays maximized when it is: such a
    /// window turns every other size down when asked in the ordinary way, so it is not asked but
    /// told (<c>SWP_NOSENDCHANGING</c>). Nothing for a window without a caption: it is full-screen
    /// or about to be.
    /// </summary>
    public void SetFrame(Rectangle frame)
    {
        if (HasCaption(_window) && ReadPlace(out Rectangle rect, out Rectangle now))
        {
            uint flags = SwpNoZOrder | SwpNoActivate | SwpAsyncWindowPos | (IsZoomed(_window) ? SwpNoSendChanging : 0);
            int left = frame.Left - (now.Left - rect.Left);
            int top = frame.Top - (now.Top - rect.Top);
            _ = SetWindowPos(_window, IntPtr.Zero, left, top, frame.Right + (rect.Right - now.Right) - left, frame.Bottom + (rect.Bottom - now.Bottom) - top, flags);
        }
    }

    /// <summary>
    /// Makes the place that a maximized, minimized or hidden window returns to
    /// <paramref name="by"/> pixels wider at the mode's side; it stays what it is. False when
    /// that could not be asked: the window is closed, or full-screen, when it keeps the place it
    /// returns to for itself.
    /// </summary>
    public bool WidenRestoredPlace(WindowMode mode, int by)
    {
        var place = new WINDOWPLACEMENT { length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!HasCaption(_window) || !GetWindowPlacement(_window, ref place))
        {
            return false;
        }

        Rectangle normal = place.rcNormalPosition.ToRectangle();
        place.rcNormalPosition = RECT.From(ClaudeStrip.WithWidth(mode, normal, normal.Width + by));
        place.flags |= PlaceAsync;
        place.showCmd = !IsWindowVisible(_window) ? ShowHidden : IsIconic(_window) ? ShowMinimizedNoActivate : ShowAsItIs;
        return SetWindowPlacement(_window, ref place);
    }

    /// <summary>
    /// Moves <paramref name="strip"/> to <paramref name="bounds"/> and puts it next to the window
    /// in the order of windows, so that whatever covers one covers the other: right behind it, or
    /// right in front of it. Never activates it.
    /// </summary>
    public void Seat(IntPtr strip, Rectangle bounds, bool isInFront)
    {
        IntPtr after = _window;
        uint flags = SwpNoActivate;
        if (isInFront)
        {
            // Right behind the window before it; with none before it that is the top (null).
            after = GetWindow(_window, GwPrevious);
            flags |= after == strip ? SwpNoZOrder : 0;
        }

        _ = SetWindowPos(strip, after, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags);
    }

    /// <summary>
    /// Puts the window next to <paramref name="strip"/> in the order of windows, without moving
    /// the strip or activating anything: right behind a strip that sits in front of it, else
    /// right in front.
    /// </summary>
    public void BringUp(IntPtr strip, bool isInFront)
    {
        IntPtr after = isInFront ? strip : GetWindow(strip, GwPrevious);
        if (_window != IntPtr.Zero && after != _window)
        {
            _ = SetWindowPos(_window, after, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpAsyncWindowPos);
        }
    }

    /// <summary>Follows <paramref name="window"/> from now on instead of the one before; <see cref="IntPtr.Zero"/>: none.</summary>
    public void Follow(IntPtr window)
    {
        foreach (IntPtr hook in _hooks)
        {
            _ = UnhookWinEvent(hook);
        }

        _hooks.Clear();
        _borders.Clear();
        _window = window;
        _thread = 0;
        if (window != IntPtr.Zero)
        {
            _thread = GetWindowThreadProcessId(window, out uint process);
            Hook(EventForeground, EventMinimizeEnd, process);
            Hook(EventDestroy, EventHide, process);
            Hook(EventLocationChange, EventLocationChange, process);
            Hook(EventCloaked, EventUncloaked, process);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Follow(IntPtr.Zero);

    private void Hook(uint first, uint last, uint process)
    {
        IntPtr hook = SetWinEventHook(first, last, IntPtr.Zero, _onEvent, process, _thread, 0);
        if (hook != IntPtr.Zero)
        {
            _hooks.Add(hook);
        }
    }

    // Object and child 0: the window itself, not a caret or a control in it.
    private void OnEvent(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time)
    {
        if (window == _window && window != IntPtr.Zero && objectId == 0 && childId == 0)
        {
            Changed?.Invoke();
        }
    }

    // The window's rectangle and the visible bounds in it. The rectangle is always the present one. The
    // compositor tells the bounds and can be behind, on a busy PC by a second and with no event when it
    // has caught up. The two then do not belong together, and the bounds are reckoned from the borders
    // the window had in this state when they last did, or has by the system's measures.
    private bool ReadPlace(out Rectangle rect, out Rectangle frame)
    {
        rect = Rectangle.Empty;
        frame = Rectangle.Empty;
        (uint, bool) state = (GetDpiForWindow(_window), IsZoomed(_window));
        if (DwmGetWindowAttribute(_window, DwmExtendedFrameBounds, out RECT visible, Marshal.SizeOf<RECT>()) != 0 || !GetWindowRect(_window, out RECT now))
        {
            return false;
        }

        rect = now.ToRectangle();
        var borders = new Borders(visible.left - now.left, visible.top - now.top, now.right - visible.right, now.bottom - visible.bottom);
        if (!borders.AreOfOneMoment)
        {
            borders = _borders.TryGetValue(state, out Borders known) ? known : SystemBorders(state.Item1, state.Item2);
        }
        else if (borders.Left > 0 && IsZoomed(_window) == state.Item2)
        {
            _borders[state] = borders;
        }

        frame = Rectangle.FromLTRB(now.left + borders.Left, now.top + borders.Top, now.right - borders.Right, now.bottom - borders.Bottom);
        return true;
    }

    // An ordinary window shows one pixel of its frame at the sides and the bottom, and all of it at the top.
    private static Borders SystemBorders(uint dpi, bool isMaximized)
    {
        int frame = GetSystemMetricsForDpi(SmCxSizeFrame, dpi) + GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
        return isMaximized ? new Borders(frame, frame, frame, frame) : new Borders(frame - 1, 0, frame - 1, frame - 1);
    }

    // The app's own windows on the desktop, the topmost first: not its tooltips, menus and overlays.
    private static List<ClaudeTopWindow> TopWindows()
    {
        var found = new List<ClaudeTopWindow>();
        _ = EnumWindows(
            (window, _) =>
            {
                if (IsWindowVisible(window) && GetWindow(window, GwOwner) == IntPtr.Zero
                    && (GetWindowLong(window, GwlExStyle) & (WsExToolWindow | WsExNoActivate)) == 0
                    && ClassOf(window) == WindowClass && IsClaude(window))
                {
                    found.Add(new ClaudeTopWindow(window, TitleOf(window)));
                }

                return true;
            },
            IntPtr.Zero);
        return found;
    }

    private static bool IsClaude(IntPtr window)
    {
        _ = GetWindowThreadProcessId(window, out uint pid);
        try
        {
            using Process process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false; // the process ended between the two calls
        }
    }

    // A full-screen window has none.
    private static bool HasCaption(IntPtr window) => (GetWindowLong(window, GwlStyle) & WsCaption) == WsCaption;

    private static string ClassOf(IntPtr window)
    {
        var text = new StringBuilder(64);
        _ = GetClassName(window, text, text.Capacity);
        return text.ToString();
    }

    private static string TitleOf(IntPtr window)
    {
        var text = new StringBuilder(512);
        _ = GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    // The invisible borders between a window's rectangle and its visible bounds.
    private readonly record struct Borders(int Left, int Top, int Right, int Bottom)
    {
        // The two sides and the bottom are equally wide, and the top is too or has none: bounds that are
        // behind a move or a new size break that.
        public bool AreOfOneMoment => Left >= 0 && Left == Right && Left == Bottom && (Top == 0 || Top == Left);
    }

    private delegate void WinEventProc(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;

        public static RECT From(Rectangle r) => new() { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom };

        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(left, top, right, bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPLACEMENT
    {
        public uint length;
        public uint flags;
        public uint showCmd;
        public Point ptMinPosition;
        public Point ptMaxPosition;
        public RECT rcNormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GUITHREADINFO
    {
        public uint cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GUITHREADINFO pgui);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventProc pfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
