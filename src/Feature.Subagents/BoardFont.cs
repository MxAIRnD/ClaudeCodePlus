using System;

namespace Feature.Subagents;

/// <summary>The size of the subagents window's text, as its menu offers it.</summary>
public enum FontSize
{
    /// <summary>The size of the system's own message font.</summary>
    Small,

    /// <summary>A sixth larger.</summary>
    Medium,

    /// <summary>A third larger.</summary>
    Large,

    /// <summary>Half as large again.</summary>
    ExtraLarge,
}

/// <summary>How large the subagents window's text is. Pure; the font itself is <see cref="SubagentsForm"/>'s part.</summary>
public static class BoardFont
{
    /// <summary>
    /// The font's size in points for <paramref name="size"/>: <paramref name="systemPoints"/> (the
    /// system's message font, normally 9) itself for <see cref="FontSize.Small"/> and for an
    /// undefined value, 7/6 of it for <see cref="FontSize.Medium"/> (10.5), 4/3 for
    /// <see cref="FontSize.Large"/> (12), 3/2 for <see cref="FontSize.ExtraLarge"/> (13.5): two
    /// pixels a step at 100% scale. A font's points are drawn at the dpi the program started with
    /// (<paramref name="systemDpi"/>), so on a monitor of another <paramref name="dpi"/> they are
    /// as many times more. Throws <see cref="ArgumentOutOfRangeException"/> for a size or a dpi
    /// that is not positive.
    /// </summary>
    public static float Points(FontSize size, float systemPoints, int dpi, int systemDpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(systemPoints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(systemDpi);
        double times = size switch
        {
            FontSize.Medium => 7.0 / 6,
            FontSize.Large => 4.0 / 3,
            FontSize.ExtraLarge => 3.0 / 2,
            _ => 1,
        };
        return (float)(systemPoints * times * dpi / systemDpi);
    }
}
