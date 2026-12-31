using System;
using System.Drawing;

namespace Feature.Subagents;

/// <summary>
/// The docked window's place: how wide the strip at a screen edge is, and which rectangle it
/// takes. Pure; asking Windows for the space is <see cref="AppBar"/>'s part.
/// </summary>
public static class DockStrip
{
    /// <summary>The strip's width when none is kept, in pixels at 96 dpi: the floating window's first width.</summary>
    public const int DefaultWidth = 400;

    /// <summary>The narrowest strip, in pixels at 96 dpi.</summary>
    public const int MinWidth = 220;

    /// <summary>
    /// The strip's width in screen pixels for a kept width (<see cref="WindowSettings.DockWidth"/>,
    /// pixels at 96 dpi; null: <see cref="DefaultWidth"/>) on a monitor of
    /// <paramref name="dpi"/> that is <paramref name="monitorWidth"/> pixels wide, held to
    /// <see cref="Limit"/>. Throws <see cref="ArgumentOutOfRangeException"/> for a dpi that is
    /// not positive.
    /// </summary>
    public static int Width(int? kept, int dpi, int monitorWidth) =>
        Limit(Scale(kept ?? DefaultWidth, dpi, 96), dpi, monitorWidth);

    /// <summary>
    /// <paramref name="width"/> (screen pixels) held between <see cref="MinWidth"/> at this dpi
    /// and half the monitor; on a monitor too narrow for both, half the monitor. Throws
    /// <see cref="ArgumentOutOfRangeException"/> for a dpi that is not positive.
    /// </summary>
    public static int Limit(int width, int dpi, int monitorWidth) =>
        Math.Min(Math.Max(width, Scale(MinWidth, dpi, 96)), monitorWidth / 2);

    /// <summary>
    /// A strip's width in screen pixels as it is kept, in pixels at 96 dpi. At more than 96 dpi
    /// <see cref="Width"/> may give the strip back a pixel wider or narrower, once: what is kept
    /// of that width is the same number again. Throws <see cref="ArgumentOutOfRangeException"/>
    /// for a dpi that is not positive.
    /// </summary>
    public static int Kept(int width, int dpi) => Scale(width, 96, dpi);

    /// <summary>
    /// The strip of <paramref name="width"/> pixels at the edge of <paramref name="area"/> that
    /// <paramref name="mode"/> names, as tall as the area. The outer edge holds: a width other
    /// than the area's moves the inner one, past the area's far edge if need be. Throws
    /// <see cref="ArgumentOutOfRangeException"/> for a mode without a screen edge: floating, or
    /// docked to Claude's window (<see cref="ClaudeStrip"/>).
    /// </summary>
    public static Rectangle AtEdge(WindowMode mode, Rectangle area, int width) => mode switch
    {
        WindowMode.DockRight => new Rectangle(area.Right - width, area.Top, width, area.Height),
        WindowMode.DockLeft => new Rectangle(area.Left, area.Top, width, area.Height),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Only a window docked to the screen has an edge."),
    };

    private static int Scale(int pixels, int toDpi, int fromDpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(toDpi, "dpi");
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fromDpi, "dpi");
        double scaled = Math.Round(pixels * (double)toDpi / fromDpi, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(scaled, int.MinValue, int.MaxValue);
    }
}
