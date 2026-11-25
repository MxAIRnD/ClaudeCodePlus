using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Feature.ContextBar;

/// <summary>
/// Reads the locator's candidates from the foreground window when it belongs to the Claude
/// desktop app (process name <c>claude</c>); otherwise reads nothing. Candidates are every
/// button UI Automation calls on screen (the footer's chips among them) and every document (the
/// app's pages: the shell page and the page of the session in front, whose value is its URL and
/// whose name is its title). Their properties come back in one cached request instead of a call
/// per property. For each model chip it then reads the chip's parent in the control view (the
/// prompt footer's row: one more element, <see cref="FooterElementKind.FooterRow"/>) and that
/// group's own buttons (marked <see cref="FooterElement.InFooterRow"/>), so the locator can tell
/// the footer's chips from other buttons at the same height. Read-only UI Automation: nothing is
/// invoked or changed in the app. A UI Automation failure while reading the candidates reads as
/// nothing; one while reading a row leaves that row out.
/// </summary>
internal static class FooterProbe
{
    private const string ClaudeProcessName = "claude";

    // The most model chips whose row is read: one per composer on screen (two panes, two chips).
    private const int MaxFooterRows = 4;

    private static readonly Condition DrawnButtons = new AndCondition(
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
        new PropertyCondition(AutomationElement.IsOffscreenProperty, false));

    private static readonly Condition Candidates = new OrCondition(
        DrawnButtons,
        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));

    /// <summary>The candidates in the foreground Claude window; empty when Claude is not in front.</summary>
    public static IReadOnlyList<FooterElement> Read()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || !IsClaude(window))
        {
            return Array.Empty<FooterElement>();
        }

        try
        {
            AutomationElement root = AutomationElement.FromHandle(window);
            // Live references: a model chip's row is reached from the chip itself. They hold no
            // more than a node each, and go when the garbage collector finalizes the elements.
            CacheRequest live = Properties(AutomationElementMode.Full);
            AutomationElementCollection found;
            using (live.Activate())
            {
                found = root.FindAll(TreeScope.Descendants, Candidates);
            }

            var elements = new List<FooterElement>(found.Count + MaxFooterRows);
            foreach (AutomationElement e in found)
            {
                elements.Add(ToElement(e));
            }

            try
            {
                AddFooterRows(found, elements, live);
            }
            catch (Exception ex) when (IsAutomationFailure(ex))
            {
                // no row this time: the locator falls back to the buttons on the chip's row
            }

            return elements;
        }
        catch (Exception ex) when (IsAutomationFailure(ex))
        {
            return Array.Empty<FooterElement>();
        }
    }

    // For each drawn model chip, up to MaxFooterRows: its parent in the control view as one more
    // element (the footer's row), and that group's own drawn buttons marked InFooterRow. A button
    // is matched to its candidate by name and bounds; no live call per candidate.
    private static void AddFooterRows(AutomationElementCollection found, List<FooterElement> elements, CacheRequest live)
    {
        int candidates = found.Count; // the rows are appended after them
        int rows = 0;
        for (int i = 0; i < candidates && rows < MaxFooterRows; i++)
        {
            FooterElement chip = elements[i];
            if (chip.Kind != FooterElementKind.Button || chip.IsOffscreen || chip.Bounds.IsEmpty
                || !chip.Name.StartsWith(FooterLocator.ModelChipPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AutomationElement? row = TreeWalker.ControlViewWalker.GetParent(found[i], live);
            if (row is null)
            {
                continue;
            }

            Rectangle bounds = ToRectangle(row.Cached.BoundingRectangle);
            if (bounds.IsEmpty)
            {
                continue;
            }

            AutomationElementCollection own;
            using (Properties(AutomationElementMode.None).Activate())
            {
                own = row.FindAll(TreeScope.Descendants, DrawnButtons);
            }

            var keys = new HashSet<(string Name, Rectangle Bounds)>();
            foreach (AutomationElement e in own)
            {
                AutomationElement.AutomationElementInformation info = e.Cached;
                keys.Add((info.Name ?? string.Empty, ToRectangle(info.BoundingRectangle)));
            }

            for (int j = 0; j < candidates; j++)
            {
                FooterElement e = elements[j];
                if (e.Kind == FooterElementKind.Button && keys.Contains((e.Name, e.Bounds)))
                {
                    elements[j] = e with { InFooterRow = true };
                }
            }

            elements.Add(new FooterElement(string.Empty, FooterElementKind.FooterRow, bounds, false));
            rows++;
        }
    }

    private static FooterElement ToElement(AutomationElement e)
    {
        AutomationElement.AutomationElementInformation info = e.Cached;
        // A document's value is its page URL; an element without the pattern answers NotSupported.
        string value = e.GetCachedPropertyValue(ValuePattern.ValueProperty, true) as string ?? string.Empty;
        return new FooterElement(info.Name ?? string.Empty, KindOf(info.ControlType), ToRectangle(info.BoundingRectangle), info.IsOffscreen, value);
    }

    private static Rectangle ToRectangle(System.Windows.Rect r) =>
        r.IsEmpty
            ? Rectangle.Empty
            : new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));

    // The five properties a FooterElement needs, fetched with the search. Mode None keeps no
    // live references; mode Full does, for the walk from a model chip to its row.
    private static CacheRequest Properties(AutomationElementMode mode)
    {
        var request = new CacheRequest { AutomationElementMode = mode };
        request.Add(AutomationElement.NameProperty);
        request.Add(AutomationElement.ControlTypeProperty);
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.IsOffscreenProperty);
        request.Add(ValuePattern.ValueProperty);
        return request;
    }

    private static bool IsAutomationFailure(Exception ex) =>
        ex is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException;

    private static bool IsClaude(IntPtr window)
    {
        _ = GetWindowThreadProcessId(window, out uint pid);
        if (pid == 0)
        {
            return false;
        }

        try
        {
            using Process process = Process.GetProcessById((int)pid);
            return string.Equals(process.ProcessName, ClaudeProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false; // the process ended between the two calls
        }
    }

    private static FooterElementKind KindOf(ControlType type) =>
        type == ControlType.Button ? FooterElementKind.Button
        : type == ControlType.Document ? FooterElementKind.Document
        : FooterElementKind.Other;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
