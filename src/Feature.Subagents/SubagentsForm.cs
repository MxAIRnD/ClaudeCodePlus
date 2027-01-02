using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Feature.CodexRuns;

namespace Feature.Subagents;

/// <summary>
/// The subagents window: every session's running and finished subagents in one column, read from
/// the files the subagents-feed mod writes (<see cref="SubagentsOptions.FeedRoot"/>), and the
/// runs of Codex those sessions started among them (<see cref="ICodexRuns"/>). A small
/// always-on-top tool window with no taskbar button, moved by its title bar and resized by its
/// edges; it never takes the focus when it appears. Its title is the count ("Subagents: 2
/// running, 5 finished"); a double-click on the title bar collapses it to that line and expands
/// it again. Once <see cref="StartWatching"/> is called it reads the feeds every second: shown
/// while there is something to show (<see cref="BoardView.Build"/>), hidden otherwise. The close
/// button hides it until another subagent starts. A click on a session's title opens the session
/// in the Claude app (<see cref="SessionLink"/>); "Stop", pressed twice, leaves a stop request
/// for the session's mod (<see cref="StopRequest"/>); "Clear finished" in its menu hides the
/// agents that have ended by then. "Dock right" and "Dock left" in the menu make it a strip at
/// that edge of the monitor it is on (<see cref="WindowMode"/>, <see cref="AppBar"/>): the same
/// column under the count as its top line, its width set by dragging its inner edge, and its
/// space kept free of other windows. "Dock to Claude" makes it the same strip at the side of the
/// Claude app's main window (<see cref="ClaudeDock"/>): it follows that window, lies under
/// whatever covers it, is hidden while the window is minimized or gone, and makes the window
/// narrower when there is no room beside it, for as long as it sits there. A strip stays with
/// nothing to show too: it neither hides nor collapses, only "Float" and the button's exit end
/// it. "Font size" in the menu sets the size of the text (<see cref="BoardFont"/>), floating and
/// docked alike. Place, size, collapsed state, the clearing time, the docking and the font size
/// are kept in <see cref="SubagentsOptions.SettingsFile"/>. It reads Claude's files and changes
/// nothing in the Claude app but its window's width.
/// </summary>
public sealed class SubagentsForm : Form
{
    private const string Title = "Subagents";
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTopmost = 0x00000008;
    private const int WmActivate = 0x0006;
    private const int WmWindowPosChanged = 0x0047;
    private const int WmDisplayChange = 0x007E;
    private const int WmNcHitTest = 0x0084;
    private const int WmNcLButtonDblClk = 0x00A3;
    private const int WmSizing = 0x0214;
    private const int HtCaption = 2;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int WmszLeft = 1;
    private const int GripWidth = 5;

    // The strip's grey edge beside Claude's window. The invisible border of a window that is not
    // maximized lies over its first 7 pixels and resizes that window; the rest is the strip's own to drag.
    private const int SeamWidth = 13;

    // The docked strip's own two parts, in the column's colors: the top line and the edge to drag.
    private static readonly Color SummaryBack = Color.FromArgb(243, 241, 236);
    private static readonly Color SummaryInk = Color.FromArgb(40, 39, 37);
    private static readonly Color Grip = Color.FromArgb(222, 219, 212);

    private readonly string? _feedRoot;
    private readonly string? _settingsFile;
    private readonly FeedFolder _feeds;
    private readonly SessionTitles _titles;
    private readonly SessionHosts _hosts;
    private readonly ICodexRuns? _codexRuns;
    private readonly BoardCanvas _canvas;
    private readonly Label _summary;
    private readonly AppBar _bar = new();
    private readonly ClaudeDock _claude;
    private readonly Timer _timer;
    private readonly Font _systemFont;
    private readonly int _systemDpi;
    private WindowSettings _settings;
    private bool _reading;
    private bool _isPlaced;
    private bool _isDragged;
    private Rectangle _strip;
    private ClaudeSeat _seat;
    private int _expandedClientHeight;
    private long _dismissedAtMs;

    /// <summary>
    /// Creates the window, hidden and not yet watching. Without <paramref name="codexRuns"/> it
    /// shows the subagents only. Throws <see cref="ArgumentNullException"/> for null options.
    /// </summary>
    public SubagentsForm(SubagentsOptions options, ICodexRuns? codexRuns = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _feedRoot = options.FeedRoot;
        _settingsFile = options.SettingsFile;
        _feeds = new FeedFolder(options.FeedRoot);
        _titles = new SessionTitles(options.DesktopSessionsRoot);
        _hosts = new SessionHosts(options.DesktopSessionsRoot);
        _codexRuns = codexRuns;
        _settings = WindowSettings.Load(options.SettingsFile);
        _claude = new ClaudeDock(_settings.ClaudeRoom);
        _claude.Changed += () =>
        {
            if (IsAtClaude && !IsDisposed)
            {
                FollowClaude();
            }
        };

        Text = Title;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = !IsAtClaude;
        _systemFont = SystemFonts.MessageBoxFont ?? Font;
        _systemDpi = DeviceDpi;
        Font = SizedFont();
        MinimumSize = new Size(220, 0);

        _canvas = new BoardCanvas { Dock = DockStyle.Fill };
        _canvas.SessionClicked += id => SessionLink.Open(id);
        _canvas.StopConfirmed += (session, agent) => StopRequest.Write(_feedRoot, session, agent);

        // The docked strip's top line, for want of a title bar; added after the column, it is laid out first.
        _summary = new Label
        {
            Dock = DockStyle.Top,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = SummaryBack,
            ForeColor = SummaryInk,
            Visible = false,
        };

        ContextMenuStrip menu = CreateMenu();
        _canvas.ContextMenuStrip = menu;
        _summary.ContextMenuStrip = menu;
        Controls.Add(_canvas);
        Controls.Add(_summary);

        _timer = new Timer { Interval = 1000 };
        _timer.Tick += async (_, _) => await TickAsync();
    }

    /// <inheritdoc/>
    protected override bool ShowWithoutActivation => true;

    /// <inheritdoc/>
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | (TopMost ? WsExTopmost : 0);
            return cp;
        }
    }

    private bool IsDocked => _settings.Mode != WindowMode.Float;

    private bool IsAtClaude => _settings.Mode is WindowMode.DockClaudeRight or WindowMode.DockClaudeLeft;

    /// <summary>Starts reading the feeds; call once, on the UI thread.</summary>
    public void StartWatching() => _timer.Start();

    /// <inheritdoc/>
    protected override void WndProc(ref Message m)
    {
        if (IsDocked)
        {
            if (!(IsAtClaude ? AnswerAtClaude(ref m) : AnswerDocked(ref m)))
            {
                base.WndProc(ref m);
            }

            return;
        }

        if (m.Msg == WmNcLButtonDblClk && m.WParam == (IntPtr)HtCaption)
        {
            SetCollapsed(!_settings.IsCollapsed, isSaved: true);
            return;
        }

        base.WndProc(ref m);
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        // The app's exit comes here too: the strip's space is given back.
        _bar.Release();
        LeaveClaude();
        base.OnHandleDestroyed(e);
    }

    /// <inheritdoc/>
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (IsDocked)
        {
            TakeStripLater();
        }
    }

    /// <inheritdoc/>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The close button hides the window until another subagent starts; the app's own exit closes it.
        // A docked strip has no close button, and Alt+F4 leaves it where it is.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            if (!IsDocked)
            {
                Dismiss();
            }
        }

        base.OnFormClosing(e);
    }

    /// <inheritdoc/>
    protected override void OnResizeBegin(EventArgs e)
    {
        _isDragged = true;
        base.OnResizeBegin(e);
        if (IsAtClaude)
        {
            // Dragged over Claude's window it has to be seen.
            _claude.Seat(Handle, _seat with { Bounds = Bounds, IsInFront = true });
        }
    }

    /// <inheritdoc/>
    protected override void OnResizeEnd(EventArgs e)
    {
        _isDragged = false;
        base.OnResizeEnd(e);
        if (IsDocked)
        {
            // The other windows make room now, once, not at every step of the drag.
            _settings = _settings with { DockWidth = DockStrip.Kept(IsAtClaude ? Width - _seat.Tuck : Width, DeviceDpi) };
            _settings.Save(_settingsFile);
            TakeStrip();
            return;
        }

        if (_settings.IsCollapsed && ClientSize.Height > Font.Height * 2)
        {
            // Dragged open by its edge: expanded from now on.
            _canvas.Visible = true;
            _settings = _settings with { IsCollapsed = false };
        }

        SaveBounds();
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
        }

        base.Dispose(disposing);
        if (disposing)
        {
            // After the window: its end gives Claude's window its width back (OnHandleDestroyed).
            _claude.Dispose();
        }
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private async Task TickAsync()
    {
        if (_reading || IsDisposed)
        {
            return;
        }

        _reading = true;
        try
        {
            long clearedAtMs = _settings.ClearedAtMs;
            BoardView view;
            try
            {
                view = await Task.Run(() => ReadView(clearedAtMs));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                // A file changed under the reading: what is shown stays, and the next second reads again.
                return;
            }

            if (!IsDisposed)
            {
                Apply(view);
            }
        }
        finally
        {
            _reading = false;
        }
    }

    // Runs off the UI thread, one call at a time: the feeds, the runs of Codex, then the titles of the sessions shown.
    private BoardView ReadView(long clearedAtMs)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        IReadOnlyList<SessionFeed> feeds = _feeds.Read(now.UtcDateTime);
        if (_codexRuns is not null)
        {
            feeds = CodexAgents.AddTo(feeds, _codexRuns.Read(now.UtcDateTime), id => _hosts.HostOf(id, now.UtcDateTime));
        }

        return BoardView.Build(feeds, feed => _titles.TitleOf(feed.HostSessionId, now.UtcDateTime), now.ToUnixTimeMilliseconds(), clearedAtMs);
    }

    private void Apply(BoardView view)
    {
        if (IsDocked)
        {
            // A long list takes longer to lay out than a step of a drag: it waits until Claude's window is let go.
            if (!IsAtClaude || !_claude.IsMoving)
            {
                _canvas.SetView(view);
                SetSummary(view.Summary);
            }

            if (IsAtClaude || !Visible || !_bar.IsRegistered || (Bounds != _strip && !_isDragged))
            {
                TakeStrip();
            }

            return;
        }

        if (view.Groups.Count == 0 || view.NewestStartMs <= _dismissedAtMs)
        {
            if (Visible)
            {
                Hide();
            }

            return;
        }

        _canvas.SetView(view);
        SetSummary(view.Summary);
        if (!Visible)
        {
            Place();
            Show();
        }
    }

    private void SetSummary(string summary)
    {
        if (Text != summary)
        {
            Text = summary;
            _summary.Text = summary;
        }
    }

    private ContextMenuStrip CreateMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Clear finished", null, (_, _) => ClearFinished());
        ToolStripItem collapse = menu.Items.Add("Collapse to the title bar (double-click it to expand)", null, (_, _) => SetCollapsed(true, isSaved: true));
        ToolStripItem hide = menu.Items.Add("Hide until the next subagent starts", null, (_, _) => Dismiss());
        menu.Items.Add(new ToolStripSeparator());
        var modes = new[]
        {
            new ToolStripMenuItem("Float", null, (_, _) => SetMode(WindowMode.Float)) { Tag = WindowMode.Float },
            new ToolStripMenuItem("Dock right", null, (_, _) => SetMode(WindowMode.DockRight)) { Tag = WindowMode.DockRight },
            new ToolStripMenuItem("Dock left", null, (_, _) => SetMode(WindowMode.DockLeft)) { Tag = WindowMode.DockLeft },
            new ToolStripMenuItem("Dock to Claude", null, (_, _) => SetMode(WindowMode.DockClaudeRight)) { Tag = WindowMode.DockClaudeRight },
            new ToolStripMenuItem("Dock to Claude, left side", null, (_, _) => SetMode(WindowMode.DockClaudeLeft)) { Tag = WindowMode.DockClaudeLeft },
        };
        menu.Items.AddRange(modes);
        menu.Items.Add(new ToolStripSeparator());
        var sizes = new[]
        {
            new ToolStripMenuItem("Small", null, (_, _) => SetFontSize(FontSize.Small)) { Tag = FontSize.Small },
            new ToolStripMenuItem("Medium", null, (_, _) => SetFontSize(FontSize.Medium)) { Tag = FontSize.Medium },
            new ToolStripMenuItem("Large", null, (_, _) => SetFontSize(FontSize.Large)) { Tag = FontSize.Large },
            new ToolStripMenuItem("Extra large", null, (_, _) => SetFontSize(FontSize.ExtraLarge)) { Tag = FontSize.ExtraLarge },
        };
        menu.Items.Add(new ToolStripMenuItem("Font size", null, sizes));
        menu.Opening += (_, _) =>
        {
            // A docked strip stays in place: what hides the floating window is not offered there.
            collapse.Visible = !IsDocked;
            hide.Visible = !IsDocked;
            foreach (ToolStripMenuItem item in modes)
            {
                item.Checked = item.Tag is WindowMode mode && mode == _settings.Mode;
            }

            foreach (ToolStripMenuItem item in sizes)
            {
                item.Checked = item.Tag is FontSize size && size == _settings.FontSize;
            }
        };
        return menu;
    }

    private void SetFontSize(FontSize size)
    {
        if (size == _settings.FontSize)
        {
            return;
        }

        _settings = _settings with { FontSize = size };
        _settings.Save(_settingsFile);
        Font = SizedFont();
        if (IsDocked)
        {
            // For the top line's height; the strip gets the same place and width again.
            TakeStrip();
        }
    }

    private Font SizedFont() => new(
        _systemFont.FontFamily, BoardFont.Points(_settings.FontSize, _systemFont.SizeInPoints, DeviceDpi, _systemDpi),
        _systemFont.Style, GraphicsUnit.Point, _systemFont.GdiCharSet);

    private void SetMode(WindowMode mode)
    {
        if (mode == _settings.Mode)
        {
            return;
        }

        if (!IsDocked)
        {
            // The place to come back to; the first strip is as wide as the window was.
            SaveBounds();
            _settings = _settings with { DockWidth = _settings.DockWidth ?? DockStrip.Kept(Width, DeviceDpi) };
        }

        LeaveClaude();
        _settings = _settings with { Mode = mode };
        _settings.Save(_settingsFile);
        if (IsAtClaude)
        {
            _bar.Release();
        }

        if (TopMost == IsAtClaude)
        {
            TopMost = !IsAtClaude;
        }

        if (IsDocked)
        {
            TakeStrip();
        }
        else
        {
            LeaveStrip();
        }

        _ = TickAsync();
    }

    // Becomes the strip, or asks for its place again after a change: at Claude's window, or at the
    // edge of the monitor the floating place is on, or of the nearest one left.
    private void TakeStrip()
    {
        if (IsAtClaude)
        {
            FollowClaude();
            return;
        }

        LayOutStrip();
        IntPtr window = Handle;
        int grip = LogicalToDeviceUnits(GripWidth);
        Padding = _settings.Mode == WindowMode.DockRight ? new Padding(grip, 0, 0, 0) : new Padding(0, 0, grip, 0);
        Rectangle monitor = DockMonitor();
        _strip = _bar.Reserve(window, _settings.Mode, monitor, DockStrip.Width(_settings.DockWidth, DeviceDpi, monitor.Width));
        Bounds = _strip;
        if (!Visible)
        {
            Show();
        }
    }

    // Sits down beside Claude's window wherever that is now; hidden while there is none to sit beside.
    private void FollowClaude()
    {
        if (_isDragged)
        {
            return;
        }

        ClaudeSeat? found = _claude.Look(_settings.Mode, _settings.DockWidth);
        KeepClaudeRoom();
        if (found is not ClaudeSeat seat)
        {
            if (Visible)
            {
                Hide();
            }

            return;
        }

        // One step for the margins and the place: the column keeps its width when Claude's window is
        // maximized or restored. With another width the whole list would be measured anew.
        IntPtr window = Handle;
        SuspendLayout();
        LayOutStrip();
        _seat = seat;
        int grip = LogicalToDeviceUnits(GripWidth);
        int seam = seat.Tuck + LogicalToDeviceUnits(SeamWidth);
        Padding = _settings.Mode == WindowMode.DockClaudeRight ? new Padding(seam, 0, grip, 0) : new Padding(grip, 0, seam, 0);
        _claude.Seat(window, seat);
        ResumeLayout(true);
        if (!Visible)
        {
            Show();
            _claude.Seat(window, seat);
        }
    }

    // Gives Claude's window its own width back and lets go of it; nothing when the strip is not there.
    private void LeaveClaude()
    {
        if (IsAtClaude)
        {
            _claude.Leave(_settings.Mode);
            KeepClaudeRoom();
        }
    }

    private void KeepClaudeRoom()
    {
        if (_settings.ClaudeRoom != _claude.Room)
        {
            _settings = _settings with { ClaudeRoom = _claude.Room };
            _settings.Save(_settingsFile);
        }
    }

    // The looks every strip has: no frame, the count as its top line.
    private void LayOutStrip()
    {
        _isPlaced = false;
        _dismissedAtMs = 0;
        BackColor = Grip;
        _canvas.Visible = true;
        _summary.Visible = true;
        if (FormBorderStyle != FormBorderStyle.None)
        {
            FormBorderStyle = FormBorderStyle.None;
        }

        int pad = Math.Max(4, Font.Height / 2);
        _summary.Height = TextRenderer.MeasureText(Title, Font).Height * 2;
        _summary.Padding = new Padding(pad, 0, pad, 0);
    }

    private void TakeStripLater()
    {
        if (IsHandleCreated)
        {
            BeginInvoke(() =>
            {
                if (IsDocked && !_isDragged && !IsDisposed)
                {
                    TakeStrip();
                }
            });
        }
    }

    private void LeaveStrip()
    {
        _bar.Release();
        _summary.Visible = false;
        Padding = Padding.Empty;
        FormBorderStyle = FormBorderStyle.SizableToolWindow;
        AppBar.SetOnTop(Handle, true);
        Place();
    }

    private Rectangle DockMonitor() => Screen.FromRectangle(_settings.Bounds ?? Rectangle.Empty).Bounds;

    // The docked strip's messages; true when one is answered here and goes no further.
    private bool AnswerDocked(ref Message m)
    {
        if (m.Msg == AppBar.TaskbarCreatedMessage)
        {
            // Explorer started again: it knows no strip, and will not tell of a full-screen program's end.
            _bar.Release();
            AppBar.SetOnTop(Handle, true);
            TakeStripLater();
            return false;
        }

        switch (m.Msg)
        {
            case AppBar.NotifyMessage:
                if (m.WParam == (IntPtr)AppBar.PositionChanged)
                {
                    TakeStripLater();
                }
                else if (m.WParam == (IntPtr)AppBar.FullScreenChanged)
                {
                    AppBar.SetOnTop(Handle, m.LParam == IntPtr.Zero);
                }

                return true;
            case WmNcHitTest:
                // The form's own part is the inner edge: the top line and the column cover the rest.
                m.Result = (IntPtr)(_settings.Mode == WindowMode.DockRight ? HtLeft : HtRight);
                return true;
            case WmSizing:
                Rectangle asked = AppBar.ReadSizing(m.LParam);
                int width = DockStrip.Limit(asked.Width, DeviceDpi, DockMonitor().Width);
                AppBar.WriteSizing(m.LParam, DockStrip.AtEdge(_settings.Mode, asked, width));
                m.Result = (IntPtr)1;
                return true;
            case WmDisplayChange:
                TakeStripLater();
                return false;
            case WmActivate:
                _bar.NoteActivated();
                return false;
            case WmWindowPosChanged:
                // Not at every step of a drag: each call waits for Explorer. The end of the drag takes the strip anew.
                if (!_isDragged)
                {
                    _bar.NoteMoved();
                }

                return false;
            default:
                return false;
        }
    }

    // The messages of a strip at Claude's window; true when one is answered here and goes no further.
    private bool AnswerAtClaude(ref Message m)
    {
        switch (m.Msg)
        {
            case WmNcHitTest:
                // The form's own parts are its two sides: the top line and the column cover the rest.
                int x = unchecked((short)m.LParam.ToInt64());
                m.Result = (IntPtr)(x < Left + (Width / 2) ? HtLeft : HtRight);
                return true;
            case WmSizing:
                Rectangle asked = AppBar.ReadSizing(m.LParam);
                int width = _seat.Tuck + DockStrip.Limit(asked.Width - _seat.Tuck, DeviceDpi, Screen.FromHandle(Handle).Bounds.Width);
                AppBar.WriteSizing(m.LParam, new Rectangle(m.WParam == (IntPtr)WmszLeft ? asked.Right - width : asked.Left, asked.Top, width, asked.Height));
                m.Result = (IntPtr)1;
                return true;
            case WmActivate:
                if ((m.WParam.ToInt64() & 0xFFFF) != 0)
                {
                    // Clicked: Claude's window comes up with it. After the message, when it is known whether a drag begins.
                    BeginInvoke(() =>
                    {
                        if (IsAtClaude && !_isDragged && !IsDisposed)
                        {
                            _claude.BringUp(Handle, _seat.IsInFront);
                        }
                    });
                }

                return false;
            default:
                return false;
        }
    }

    // The first showing, and the way back from docking: the saved place when it is still on a screen, else the lower right corner.
    private void Place()
    {
        if (_isPlaced)
        {
            return;
        }

        var areas = new List<Rectangle>();
        foreach (Screen screen in Screen.AllScreens)
        {
            // Asked anew: a Screen may still remember the area as it was without the strip's space.
            areas.Add(Screen.FromRectangle(screen.Bounds).WorkingArea);
        }

        int dpi = DeviceDpi;
        Bounds = WindowSettings.Place(_settings.Bounds, areas, new Size(400 * dpi / 96, 360 * dpi / 96), 24 * dpi / 96);
        _isPlaced = true;
        if (_settings.IsCollapsed)
        {
            SetCollapsed(true, isSaved: false);
        }
    }

    private void SetCollapsed(bool isCollapsed, bool isSaved)
    {
        if (isCollapsed)
        {
            if (ClientSize.Height > 0)
            {
                _expandedClientHeight = ClientSize.Height;
            }

            _canvas.Visible = false;
            ClientSize = new Size(ClientSize.Width, 0);
        }
        else
        {
            _canvas.Visible = true;
            ClientSize = new Size(ClientSize.Width, Math.Max(_expandedClientHeight, Font.Height * 6));
        }

        _settings = _settings with { IsCollapsed = isCollapsed };
        if (isSaved)
        {
            SaveBounds();
        }
    }

    private void SaveBounds()
    {
        if (!_isPlaced)
        {
            return;
        }

        int height = _settings.IsCollapsed ? Height - ClientSize.Height + _expandedClientHeight : Height;
        _settings = _settings with { X = Left, Y = Top, Width = Width, Height = height };
        _settings.Save(_settingsFile);
    }

    private void ClearFinished()
    {
        _settings = _settings with { ClearedAtMs = NowMs() };
        _settings.Save(_settingsFile);
        _ = TickAsync();
    }

    private void Dismiss()
    {
        _dismissedAtMs = NowMs();
        Hide();
    }
}
