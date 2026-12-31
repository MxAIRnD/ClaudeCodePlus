using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace Feature.Subagents;

/// <summary>
/// One window's registration with Explorer as an app bar (<c>SHAppBarMessage</c>): a strip at a
/// screen edge that is taken out of the monitor's work area, so that other windows maximize
/// beside it. Explorer reports changes to the window as <see cref="NotifyMessage"/>, with
/// <see cref="PositionChanged"/> or <see cref="FullScreenChanged"/> in <c>wParam</c>.
/// <see cref="Release"/> gives the space back at once; a process that dies without it leaves
/// that to Explorer, which does it within a second (measured on Windows build 26300,
/// 2026-12-31).
/// </summary>
internal sealed class AppBar
{
    /// <summary>The window message Explorer reports to an app bar with (<c>WM_APP + 1</c>).</summary>
    public const int NotifyMessage = 0x8000 + 1;

    /// <summary><c>ABN_POSCHANGED</c>: the taskbar or another app bar changed; the place has to be asked for again.</summary>
    public const int PositionChanged = 1;

    /// <summary><c>ABN_FULLSCREENAPP</c>: a full-screen program opened (<c>lParam</c> not 0) or the last one closed (0).</summary>
    public const int FullScreenChanged = 2;

    private const uint AbmNew = 0;
    private const uint AbmRemove = 1;
    private const uint AbmQueryPos = 2;
    private const uint AbmSetPos = 3;
    private const uint AbmActivate = 6;
    private const uint AbmWindowPosChanged = 9;
    private const uint AbeLeft = 0;
    private const uint AbeRight = 2;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private static readonly IntPtr HwndBottom = new(1);
    private static readonly IntPtr HwndTopmost = new(-1);

    private IntPtr _window;

    /// <summary>The message a new Explorer sends to every window when its taskbar is up: it knows no app bar yet.</summary>
    public static int TaskbarCreatedMessage { get; } = (int)RegisterWindowMessage("TaskbarCreated");

    /// <summary>Whether Explorer has the window as an app bar, as far as we know.</summary>
    public bool IsRegistered => _window != IntPtr.Zero;

    /// <summary>
    /// Takes the strip of <paramref name="width"/> pixels at <paramref name="mode"/>'s edge of
    /// <paramref name="monitor"/> (its whole bounds), registering <paramref name="window"/>
    /// first when it is not. Returns the rectangle to move the window to: Explorer keeps it
    /// clear of the taskbar and of other app bars. Without an Explorer to ask it is the
    /// monitor's edge itself, nothing is reserved, and <see cref="IsRegistered"/> stays false.
    /// </summary>
    public Rectangle Reserve(IntPtr window, WindowMode mode, Rectangle monitor, int width)
    {
        APPBARDATA data = DataFor(window);
        if (!IsRegistered && SHAppBarMessage(AbmNew, ref data) != UIntPtr.Zero)
        {
            _window = window;
        }

        Rectangle strip = DockStrip.AtEdge(mode, monitor, width);
        if (!IsRegistered)
        {
            return strip;
        }

        // Explorer moves the asked rectangle's edges out of the way of the others; the width is ours to put right.
        data.uEdge = mode == WindowMode.DockRight ? AbeRight : AbeLeft;
        data.rc = RECT.From(strip);
        _ = SHAppBarMessage(AbmQueryPos, ref data);
        data.rc = RECT.From(DockStrip.AtEdge(mode, data.rc.ToRectangle(), width));
        _ = SHAppBarMessage(AbmSetPos, ref data);
        return data.rc.ToRectangle();
    }

    /// <summary>Gives the space back and ends the registration; nothing when there is none.</summary>
    public void Release()
    {
        if (IsRegistered)
        {
            Send(AbmRemove);
            _window = IntPtr.Zero;
        }
    }

    /// <summary>Tells Explorer the strip was activated, as an app bar has to on <c>WM_ACTIVATE</c>.</summary>
    public void NoteActivated() => Send(AbmActivate);

    /// <summary>Tells Explorer the strip moved, as an app bar has to on <c>WM_WINDOWPOSCHANGED</c>. Waits for Explorer, like every call here.</summary>
    public void NoteMoved() => Send(AbmWindowPosChanged);

    /// <summary>Puts <paramref name="window"/> above the others for good, or below them all; never activates it.</summary>
    public static void SetOnTop(IntPtr window, bool isOnTop) =>
        _ = SetWindowPos(window, isOnTop ? HwndTopmost : HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);

    /// <summary>The rectangle a <c>WM_SIZING</c> message points to.</summary>
    public static Rectangle ReadSizing(IntPtr lParam) => Marshal.PtrToStructure<RECT>(lParam).ToRectangle();

    /// <summary>Answers a <c>WM_SIZING</c> message with <paramref name="bounds"/>.</summary>
    public static void WriteSizing(IntPtr lParam, Rectangle bounds) => Marshal.StructureToPtr(RECT.From(bounds), lParam, false);

    private static APPBARDATA DataFor(IntPtr window) =>
        new() { cbSize = (uint)Marshal.SizeOf<APPBARDATA>(), hWnd = window, uCallbackMessage = NotifyMessage };

    private void Send(uint message)
    {
        if (IsRegistered)
        {
            APPBARDATA data = DataFor(_window);
            _ = SHAppBarMessage(message, ref data);
        }
    }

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
    private struct APPBARDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [DllImport("shell32.dll")]
    private static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
}
