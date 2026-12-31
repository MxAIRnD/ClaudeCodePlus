using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Feature.Subagents;

/// <summary>How the subagents window sits on the screen.</summary>
public enum WindowMode
{
    /// <summary>A small window at a place of its own, shown while there is something to show.</summary>
    Float,

    /// <summary>A strip at the monitor's right edge, with its space kept free of other windows.</summary>
    DockRight,

    /// <summary>The same at the left edge.</summary>
    DockLeft,

    /// <summary>A strip at the right side of the Claude app's main window, which it follows.</summary>
    DockClaudeRight,

    /// <summary>The same at the left side.</summary>
    DockClaudeLeft,
}

/// <summary>
/// What the subagents window keeps between starts, in its settings file
/// (<see cref="SubagentsOptions.SettingsFile"/>).
/// </summary>
/// <param name="X">The floating window's left edge, screen pixels; null before it was ever placed. Docking leaves its place and size as they are.</param>
/// <param name="Y">The floating window's top edge.</param>
/// <param name="Width">The floating window's width.</param>
/// <param name="Height">The floating window's height when not collapsed.</param>
/// <param name="IsCollapsed">Whether the floating window is collapsed to its title bar.</param>
/// <param name="ClearedAtMs">When "Clear finished" was last pressed, Unix milliseconds: agents that ended by then stay hidden. 0: never.</param>
/// <param name="Mode">Whether the window floats or is docked, and to what. At a screen edge it is on the monitor its floating place is on.</param>
/// <param name="DockWidth">The docked strip's width, pixels at 96 dpi (<see cref="DockStrip.Width"/>); null before it was ever docked.</param>
/// <param name="ClaudeRoom">What Claude's window has given up for the strip at this moment; null for nothing. Kept, so that it comes back after the program was killed too.</param>
/// <param name="FontSize">The size of the window's text, floating and docked.</param>
public sealed record WindowSettings(int? X, int? Y, int? Width, int? Height, bool IsCollapsed, long ClearedAtMs, WindowMode Mode = WindowMode.Float, int? DockWidth = null, ClaudeRoom? ClaudeRoom = null, FontSize FontSize = FontSize.Small)
{
    private const string FloatName = "float";
    private const string DockRightName = "dockRight";
    private const string DockLeftName = "dockLeft";
    private const string DockClaudeRightName = "dockClaudeRight";
    private const string DockClaudeLeftName = "dockClaudeLeft";
    private const string SmallName = "small";
    private const string MediumName = "medium";
    private const string LargeName = "large";
    private const string ExtraLargeName = "extraLarge";

    /// <summary>Nothing kept yet: no place, not collapsed, nothing cleared, floating, small text.</summary>
    public static WindowSettings Default { get; } = new(null, null, null, null, false, 0);

    /// <summary>The floating window's saved place and size; null unless all four are there and the size is positive.</summary>
    public Rectangle? Bounds =>
        X is int x && Y is int y && Width is int w && Height is int h && w > 0 && h > 0 ? new Rectangle(x, y, w, h) : null;

    /// <summary>
    /// Parses a settings file's text: a JSON object with optionally <c>x</c>, <c>y</c>,
    /// <c>width</c>, <c>height</c> (integers), <c>isCollapsed</c> (a boolean), <c>clearedAt</c>
    /// (an integer), <c>mode</c> (<c>"float"</c>, <c>"dockRight"</c>, <c>"dockLeft"</c>,
    /// <c>"dockClaudeRight"</c> or <c>"dockClaudeLeft"</c>), <c>dockWidth</c> (an integer),
    /// <c>claudeOwnWidth</c> and <c>claudeLeftWidth</c> (integers, the two of
    /// <see cref="ClaudeRoom"/>: absent unless both are there and positive) and <c>fontSize</c>
    /// (<c>"small"</c>, <c>"medium"</c>, <c>"large"</c> or <c>"extraLarge"</c>). A missing or
    /// differently typed field reads as absent, an absent or unknown mode as floating, an absent
    /// or unknown font size as small: a file written by an earlier version loads as it was.
    /// <see cref="Default"/> for anything else, malformed JSON included. Throws
    /// <see cref="ArgumentNullException"/> for null.
    /// </summary>
    public static WindowSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Default;
            }

            bool isCollapsed = root.TryGetProperty("isCollapsed", out JsonElement collapsed) && collapsed.ValueKind == JsonValueKind.True;
            long clearedAt = root.TryGetProperty("clearedAt", out JsonElement cleared) && cleared.ValueKind == JsonValueKind.Number && cleared.TryGetInt64(out long c) ? c : 0;
            return new WindowSettings(Integer(root, "x"), Integer(root, "y"), Integer(root, "width"), Integer(root, "height"), isCollapsed, clearedAt, ModeIn(root), Integer(root, "dockWidth"), RoomIn(root), FontSizeIn(root));
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    /// <summary>The settings as the file's text: what <see cref="Parse"/> reads back to an equal value.</summary>
    public string ToJson() => string.Create(
        CultureInfo.InvariantCulture,
        $"{{\"x\":{Number(X)},\"y\":{Number(Y)},\"width\":{Number(Width)},\"height\":{Number(Height)},\"isCollapsed\":{(IsCollapsed ? "true" : "false")},\"clearedAt\":{ClearedAtMs},\"mode\":\"{NameOf(Mode)}\",\"dockWidth\":{Number(DockWidth)},\"claudeOwnWidth\":{Number(ClaudeRoom?.Own)},\"claudeLeftWidth\":{Number(ClaudeRoom?.Left)},\"fontSize\":\"{NameOf(FontSize)}\"}}");

    /// <summary>
    /// Reads the settings file at <paramref name="path"/>; <see cref="Default"/> when the path is
    /// null, or the file is missing, cannot be read, or is not a settings file.
    /// </summary>
    public static WindowSettings Load(string? path)
    {
        if (path is null)
        {
            return Default;
        }

        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Default;
        }
    }

    /// <summary>
    /// Writes the settings to <paramref name="path"/>, creating its folder. True when written;
    /// false when the path is null or the write failed (the window then keeps its settings in
    /// memory only).
    /// </summary>
    public bool Save(string? path)
    {
        if (path is null)
        {
            return false;
        }

        try
        {
            string? folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            File.WriteAllText(path, ToJson());
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Where the window goes on these screens: <paramref name="saved"/> when its title strip
    /// (its top 30 pixels) lies on one of <paramref name="workingAreas"/> for at least 80 pixels
    /// of width and 10 of height, so that it can be reached and dragged; otherwise <paramref name="fallback"/>
    /// in the lower right corner of the first working area, <paramref name="margin"/> pixels
    /// from its edges (at <c>(100, 100)</c> when there is no working area at all). Pure. Throws
    /// <see cref="ArgumentNullException"/> for a null list.
    /// </summary>
    public static Rectangle Place(Rectangle? saved, IReadOnlyList<Rectangle> workingAreas, Size fallback, int margin)
    {
        ArgumentNullException.ThrowIfNull(workingAreas);
        if (saved is Rectangle s)
        {
            var strip = new Rectangle(s.Left, s.Top, s.Width, 30);
            foreach (Rectangle area in workingAreas)
            {
                Rectangle shown = Rectangle.Intersect(strip, area);
                if (shown.Width >= 80 && shown.Height >= 10)
                {
                    return s;
                }
            }
        }

        if (workingAreas.Count == 0)
        {
            return new Rectangle(new Point(100, 100), fallback);
        }

        Rectangle first = workingAreas[0];
        return new Rectangle(first.Right - fallback.Width - margin, first.Bottom - fallback.Height - margin, fallback.Width, fallback.Height);
    }

    private static string NameOf(WindowMode mode) => mode switch
    {
        WindowMode.DockRight => DockRightName,
        WindowMode.DockLeft => DockLeftName,
        WindowMode.DockClaudeRight => DockClaudeRightName,
        WindowMode.DockClaudeLeft => DockClaudeLeftName,
        _ => FloatName,
    };

    private static WindowMode ModeIn(JsonElement root) =>
        !root.TryGetProperty("mode", out JsonElement mode) || mode.ValueKind != JsonValueKind.String ? WindowMode.Float
        : mode.ValueEquals(DockRightName) ? WindowMode.DockRight
        : mode.ValueEquals(DockLeftName) ? WindowMode.DockLeft
        : mode.ValueEquals(DockClaudeRightName) ? WindowMode.DockClaudeRight
        : mode.ValueEquals(DockClaudeLeftName) ? WindowMode.DockClaudeLeft
        : WindowMode.Float;

    private static ClaudeRoom? RoomIn(JsonElement root) =>
        Integer(root, "claudeOwnWidth") is int own && Integer(root, "claudeLeftWidth") is int left && own > 0 && left > 0 ? new ClaudeRoom(own, left) : null;

    private static string NameOf(FontSize size) => size switch
    {
        FontSize.Medium => MediumName,
        FontSize.Large => LargeName,
        FontSize.ExtraLarge => ExtraLargeName,
        _ => SmallName,
    };

    private static FontSize FontSizeIn(JsonElement root) =>
        !root.TryGetProperty("fontSize", out JsonElement size) || size.ValueKind != JsonValueKind.String ? FontSize.Small
        : size.ValueEquals(MediumName) ? FontSize.Medium
        : size.ValueEquals(LargeName) ? FontSize.Large
        : size.ValueEquals(ExtraLargeName) ? FontSize.ExtraLarge
        : FontSize.Small;

    private static string Number(int? n) => n is int value ? value.ToString(CultureInfo.InvariantCulture) : "null";

    private static int? Integer(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n)
            ? n
            : null;
}
