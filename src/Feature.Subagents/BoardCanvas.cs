using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Feature.Subagents;

/// <summary>
/// The subagents window's body: the view's sessions and their agents drawn in one column, each
/// title wrapped to the width (never cut), with a vertical scroll bar when the column is taller
/// than the window; "No subagents" when the view is empty. A session's title is a link when the session has a desktop id; a running
/// agent the mod can stop has a "Stop" button that asks once more ("Sure?") before it reports.
/// </summary>
internal sealed class BoardCanvas : ScrollableControl
{
    private const TextFormatFlags Wrapped = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private const TextFormatFlags OneLine = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private const TextFormatFlags Clipped = TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    private const TextFormatFlags Centered = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
    private const string FactsSeparator = " · ";
    private const string StopLabel = "Stop";
    private const string SureLabel = "Sure?";
    private const string NothingLabel = "No subagents";
    private const int ArmedForMs = 4000;
    private const int NoteLines = 2;

    // Close to the Claude app's light theme, as the chip-row button is.
    private static readonly Color Back = Color.FromArgb(255, 255, 255);
    private static readonly Color Hover = Color.FromArgb(243, 241, 236);
    private static readonly Color Line = Color.FromArgb(222, 219, 212);
    private static readonly Color Ink = Color.FromArgb(40, 39, 37);
    private static readonly Color InkDone = Color.FromArgb(84, 82, 78);
    private static readonly Color Dim = Color.FromArgb(120, 117, 111);
    private static readonly Color Accent = Color.FromArgb(217, 119, 87);
    private static readonly Color Green = Color.FromArgb(22, 163, 74);
    private static readonly Color Red = Color.FromArgb(220, 38, 38);
    private static readonly Color Amber = Color.FromArgb(202, 138, 4);

    private readonly List<Piece> _pieces = new();
    private BoardView _view = BoardView.Empty;
    private Font? _bold;
    private Armed? _armed;
    private Piece? _hover;
    private int _arrangedWidth = -1;
    private bool _arranging;

    public BoardCanvas()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable,
            true);
        AutoScroll = true;
        BackColor = Back;
    }

    private enum PieceKind
    {
        SessionTitle,
        Glyph,
        Title,
        Facts,
        Note,
        Stop,
    }

    /// <summary>Raised on a click on a session's title, with the session's desktop id.</summary>
    public event Action<string>? SessionClicked;

    /// <summary>Raised on the second click on an agent's stop button, with the session's feed name and the agent's id.</summary>
    public event Action<string, string>? StopConfirmed;

    /// <summary>Draws <paramref name="view"/> from now on; a view that draws the same as the one shown changes nothing.</summary>
    public void SetView(BoardView view)
    {
        bool isStale = _armed is Armed armed && NowMs() > armed.UntilMs;
        if (isStale)
        {
            _armed = null;
        }

        if (!isStale && view.Signature == _view.Signature)
        {
            return;
        }

        _view = view;
        Arrange();
        _hover = ClientRectangle.Contains(PointToClient(MousePosition)) ? PieceAt(PointToClient(MousePosition)) : null;
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        if (ClientSize.Width != _arrangedWidth)
        {
            Arrange();
            Invalidate();
        }
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _bold?.Dispose();
        _bold = null;
        Arrange();
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Piece? hit = PieceAt(e.Location);
        if (!ReferenceEquals(hit, _hover))
        {
            _hover = hit;
            Cursor = hit is null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover is not null)
        {
            _hover = null;
            Cursor = Cursors.Default;
            Invalidate();
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left || PieceAt(e.Location) is not Piece hit)
        {
            return;
        }

        if (hit.Kind == PieceKind.SessionTitle)
        {
            SessionClicked?.Invoke(hit.Group.HostSessionId!);
            return;
        }

        string agentId = hit.Row!.Agent.Id;
        if (IsArmed(hit))
        {
            _armed = null;
            StopConfirmed?.Invoke(hit.Group.SessionName, agentId);
        }
        else
        {
            _armed = new Armed(hit.Group.SessionName, agentId, NowMs() + ArmedForMs);
        }

        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Point origin = AutoScrollPosition;
        if (_view.Groups.Count == 0)
        {
            // Seen in the docked window only: the floating one hides with nothing to show.
            int pad = Math.Max(4, Font.Height / 2);
            TextRenderer.DrawText(g, NothingLabel, Font, new Point(pad, pad), Dim, OneLine);
        }

        foreach (Piece piece in _pieces)
        {
            Rectangle r = piece.Bounds;
            r.Offset(origin);
            if (!r.IntersectsWith(e.ClipRectangle))
            {
                continue;
            }

            bool isHover = ReferenceEquals(piece, _hover);
            switch (piece.Kind)
            {
                case PieceKind.SessionTitle:
                    TextRenderer.DrawText(g, piece.Text, Bold(), r, isHover ? Accent : Ink, Wrapped);
                    break;
                case PieceKind.Glyph:
                    DrawGlyph(g, r, piece.Row!);
                    break;
                case PieceKind.Title:
                    TextRenderer.DrawText(g, piece.Text, Font, r, piece.Row!.Agent.IsLive ? Ink : InkDone, Wrapped);
                    break;
                case PieceKind.Facts:
                    TextRenderer.DrawText(g, piece.Text, Font, r, piece.Row!.IsAmber ? Amber : Dim, Wrapped);
                    break;
                case PieceKind.Note:
                    TextRenderer.DrawText(g, piece.Text, Font, r, Dim, Clipped);
                    break;
                case PieceKind.Stop:
                    DrawStop(g, r, IsArmed(piece), isHover);
                    break;
            }
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _bold?.Dispose();
        }

        base.Dispose(disposing);
    }

    private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    // The facts line with a no-break space inside each fact, so that a line breaks only at the " · " between facts.
    private static string Unbroken(string facts) =>
        string.Join(FactsSeparator, facts.Split(FactsSeparator).Select(fact => fact.Replace(' ', '\u00A0')));

    private Font Bold() => _bold ??= new Font(Font, FontStyle.Bold);

    private bool IsArmed(Piece piece) =>
        piece.Row is not null
        && _armed is Armed armed
        && armed.SessionName == piece.Group.SessionName
        && armed.AgentId == piece.Row.Agent.Id
        && NowMs() <= armed.UntilMs;

    private Piece? PieceAt(Point client)
    {
        var point = new Point(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);
        foreach (Piece piece in _pieces)
        {
            bool isActive = piece.Kind == PieceKind.Stop
                || (piece.Kind == PieceKind.SessionTitle && SessionLink.IsHostSessionId(piece.Group.HostSessionId));
            if (isActive && piece.Bounds.Contains(point))
            {
                return piece;
            }
        }

        return null;
    }

    // Lays the view out for the current width, in the column's own coordinates (the scroll
    // position is applied when drawing and when hit-testing). A scroll bar that appears or goes
    // changes the width: one more pass then settles it.
    private void Arrange()
    {
        if (_arranging || IsDisposed)
        {
            return;
        }

        _arranging = true;
        try
        {
            for (int pass = 0; pass < 2; pass++)
            {
                int width = ClientSize.Width;
                int height = ArrangeFor(width);
                _arrangedWidth = width;
                var size = new Size(0, height);
                if (AutoScrollMinSize != size)
                {
                    AutoScrollMinSize = size;
                }

                if (ClientSize.Width == width)
                {
                    break;
                }
            }
        }
        finally
        {
            _arranging = false;
        }
    }

    private int ArrangeFor(int width)
    {
        _pieces.Clear();
        int line = Font.Height;
        int pad = Math.Max(4, line / 2);
        int textLeft = pad + line + (pad / 2);
        int stopWidth = TextRenderer.MeasureText(SureLabel, Font, new Size(int.MaxValue, int.MaxValue), OneLine).Width + (pad * 2);
        int y = pad;
        foreach (BoardGroup group in _view.Groups)
        {
            int titleWidth = Math.Max(1, width - (pad * 2));
            Size title = TextRenderer.MeasureText(group.Title, Bold(), new Size(titleWidth, int.MaxValue), Wrapped);
            int titleHeight = Math.Max(line, title.Height);
            _pieces.Add(new Piece(PieceKind.SessionTitle, new Rectangle(pad, y, Math.Min(Math.Max(1, title.Width), titleWidth), titleHeight), group.Title, group, null));
            y += titleHeight + (pad / 2);
            foreach (BoardRow row in group.Rows)
            {
                // The stop button sits beside the title only: the lines under it have the whole width.
                // It is a little taller than a line, half of that above and half below, so that a
                // row with one is as high as a row without.
                bool hasStop = row.Agent.IsLive && row.Agent.IsStoppable && !group.IsSilent;
                int textWidth = Math.Max(1, width - textLeft - pad);
                int nameWidth = hasStop ? Math.Max(1, textWidth - stopWidth - pad) : textWidth;
                int stopRise = pad / 4;
                if (hasStop)
                {
                    _pieces.Add(new Piece(PieceKind.Stop, new Rectangle(width - pad - stopWidth, y - stopRise, stopWidth, line + (stopRise * 2)), StopLabel, group, row));
                }

                _pieces.Add(new Piece(PieceKind.Glyph, new Rectangle(pad, y, line, line), string.Empty, group, row));
                Size name = TextRenderer.MeasureText(row.Agent.Title, Font, new Size(nameWidth, int.MaxValue), Wrapped);
                int nameHeight = Math.Max(line, name.Height);
                _pieces.Add(new Piece(PieceKind.Title, new Rectangle(textLeft, y, nameWidth, nameHeight), row.Agent.Title, group, row));
                y += nameHeight;

                // The facts wrap between facts, never inside one ("4m 12s", "about $0.42"), and are never cut.
                string facts = Unbroken(row.Facts);
                Size figures = TextRenderer.MeasureText(facts, Font, new Size(textWidth, int.MaxValue), Wrapped);
                int factsHeight = Math.Max(line, figures.Height);
                _pieces.Add(new Piece(PieceKind.Facts, new Rectangle(textLeft, y, textWidth, factsHeight), facts, group, row));
                y += factsHeight;
                if (row.Note.Length > 0)
                {
                    Size note = TextRenderer.MeasureText(row.Note, Font, new Size(textWidth, int.MaxValue), Wrapped);
                    int noteHeight = Math.Min(Math.Max(line, note.Height), line * NoteLines);
                    _pieces.Add(new Piece(PieceKind.Note, new Rectangle(textLeft, y, textWidth, noteHeight), row.Note, group, row));
                    y += noteHeight;
                }

                y += pad / 2;
            }

            y += pad / 2;
        }

        return y;
    }

    private void DrawGlyph(Graphics g, Rectangle r, BoardRow row)
    {
        float d = r.Height * 0.5f;
        float x = r.Left + ((r.Width - d) / 2f);
        float y = r.Top + ((r.Height - d) / 2f);
        float stroke = Math.Max(1.5f, d / 5f);
        switch (row.Agent.Status)
        {
            case AgentStatus.Running:
                using (var fill = new SolidBrush(row.IsAmber ? Amber : Accent))
                {
                    g.FillEllipse(fill, x, y, d, d);
                }

                break;
            case AgentStatus.Waiting:
                using (var pen = new Pen(Amber, stroke))
                {
                    g.DrawEllipse(pen, x, y, d, d);
                }

                break;
            case AgentStatus.Completed:
                using (var pen = new Pen(Green, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLines(pen, new[]
                    {
                        new PointF(x, y + (d * 0.55f)),
                        new PointF(x + (d * 0.38f), y + (d * 0.9f)),
                        new PointF(x + d, y + (d * 0.1f)),
                    });
                }

                break;
            case AgentStatus.Failed:
                using (var pen = new Pen(Red, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, x, y, x + d, y + d);
                    g.DrawLine(pen, x, y + d, x + d, y);
                }

                break;
            default:
                using (var fill = new SolidBrush(Dim))
                {
                    g.FillRectangle(fill, x + (d * 0.1f), y + (d * 0.1f), d * 0.8f, d * 0.8f);
                }

                break;
        }
    }

    private void DrawStop(Graphics g, Rectangle r, bool isArmed, bool isHover)
    {
        var box = new Rectangle(r.Left, r.Top, r.Width - 1, r.Height - 1);
        using (var fill = new SolidBrush(isArmed ? Red : isHover ? Hover : Back))
        using (var pen = new Pen(isArmed ? Red : Line))
        {
            g.FillRectangle(fill, box);
            g.DrawRectangle(pen, box);
        }

        TextRenderer.DrawText(g, isArmed ? SureLabel : StopLabel, Font, r, isArmed ? Back : Ink, Centered);
    }

    private sealed record Piece(PieceKind Kind, Rectangle Bounds, string Text, BoardGroup Group, BoardRow? Row);

    private readonly record struct Armed(string SessionName, string AgentId, long UntilMs);
}
