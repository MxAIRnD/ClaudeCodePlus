using System;
using System.Collections.Generic;
using System.Drawing;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>
/// Black-box behavior of <see cref="ClaudeStrip"/>: which of the app's windows the strip goes to,
/// where it sits beside it, and the width that window gives up and gets back.
/// </summary>
public sealed class ClaudeStripTests
{
    private const int MinWidth = 640;

    private static readonly Rectangle Area = new(0, 0, 1920, 1040);
    private static readonly IntPtr A = new(11);
    private static readonly IntPtr B = new(22);
    private static readonly IntPtr C = new(33);

    [Fact]
    public void Without_any_window_there_is_none_to_go_to()
    {
        Assert.Equal(IntPtr.Zero, ClaudeStrip.Choose(Array.Empty<ClaudeTopWindow>(), IntPtr.Zero));
        Assert.Equal(IntPtr.Zero, ClaudeStrip.Choose(Array.Empty<ClaudeTopWindow>(), A));
    }

    [Theory]
    [InlineData("Claude")]
    [InlineData("Some session — Claude")]
    [InlineData("Some session - Claude")]
    public void A_main_window_wins_over_a_session_in_a_window_of_its_own(string mainTitle)
    {
        ClaudeTopWindow popOut = new(A, "Some session");
        ClaudeTopWindow main = new(B, mainTitle);

        Assert.Equal(B, ClaudeStrip.Choose(new[] { popOut, main }, IntPtr.Zero));
        Assert.Equal(B, ClaudeStrip.Choose(new[] { main, popOut }, IntPtr.Zero));
        Assert.Equal(B, ClaudeStrip.Choose(new[] { popOut, main }, A));
        Assert.Equal(B, ClaudeStrip.Choose(new[] { main, popOut }, A));
    }

    [Fact]
    public void Of_several_main_windows_the_followed_one_wins_else_the_topmost()
    {
        ClaudeTopWindow[] windows = { new(A, "First — Claude"), new(B, "Claude"), new(C, "Third - Claude") };

        Assert.Equal(A, ClaudeStrip.Choose(windows, A));
        Assert.Equal(B, ClaudeStrip.Choose(windows, B));
        Assert.Equal(C, ClaudeStrip.Choose(windows, C));
        Assert.Equal(A, ClaudeStrip.Choose(windows, IntPtr.Zero));
        Assert.Equal(A, ClaudeStrip.Choose(windows, new IntPtr(99)));
    }

    [Fact]
    public void Without_a_main_window_the_followed_one_wins_else_the_topmost()
    {
        ClaudeTopWindow[] windows = { new(A, "First"), new(B, ""), new(C, "Third") };

        Assert.Equal(A, ClaudeStrip.Choose(windows, A));
        Assert.Equal(B, ClaudeStrip.Choose(windows, B));
        Assert.Equal(C, ClaudeStrip.Choose(windows, C));
        Assert.Equal(A, ClaudeStrip.Choose(windows, IntPtr.Zero));
        Assert.Equal(A, ClaudeStrip.Choose(windows, new IntPtr(99)));
    }

    [Fact]
    public void Null_windows_throw()
    {
        Assert.Throws<ArgumentNullException>(() => ClaudeStrip.Choose(null!, IntPtr.Zero));
    }

    [Theory]
    [InlineData("Claude", true)]
    [InlineData("Some session — Claude", true)]
    [InlineData("Some session - Claude", true)]
    [InlineData("a — b — Claude", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("claude", false)]
    [InlineData("Some session — claude", false)]
    [InlineData("Claude Code", false)]
    [InlineData("MyClaude", false)]
    [InlineData("Ask Claude", false)]
    [InlineData("Claude — Some session", false)]
    [InlineData("Some session", false)]
    public void A_main_window_is_told_by_its_title(string? title, bool expected)
    {
        Assert.Equal(expected, ClaudeStrip.IsMain(title));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 100, 50, 900)]
    [InlineData(WindowMode.DockClaudeLeft, 100, 50, -200)]
    [InlineData(WindowMode.DockClaudeRight, -1900, -180, -1100)]
    [InlineData(WindowMode.DockClaudeLeft, -1900, -180, -2200)]
    public void The_strip_touches_the_window_at_its_side_and_is_as_tall(WindowMode mode, int x, int y, int expectedLeft)
    {
        Rectangle strip = ClaudeStrip.Beside(mode, new Rectangle(x, y, 800, 600), 300);

        Assert.Equal(new Rectangle(expectedLeft, y, 300, 600), strip);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 100, 1000)]
    [InlineData(WindowMode.DockClaudeRight, 100, 1420)]
    [InlineData(WindowMode.DockClaudeRight, -300, 1820)]
    [InlineData(WindowMode.DockClaudeLeft, 820, 1000)]
    [InlineData(WindowMode.DockClaudeLeft, 400, 1420)]
    [InlineData(WindowMode.DockClaudeLeft, 400, 1820)]
    public void A_window_with_room_beside_it_stays_as_it_is(WindowMode mode, int x, int width)
    {
        var claude = new Rectangle(x, 40, width, 900);

        Assert.Equal((claude, (ClaudeRoom?)null), ClaudeStrip.MakeRoom(mode, claude, false, null, Area, 400, MinWidth));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 100, 1421, 100, 1420)]
    [InlineData(WindowMode.DockClaudeRight, 300, 1500, 300, 1220)]
    [InlineData(WindowMode.DockClaudeRight, 420, 1500, 420, 1100)]
    [InlineData(WindowMode.DockClaudeRight, 700, 1500, 700, 820)]
    [InlineData(WindowMode.DockClaudeLeft, 399, 1421, 400, 1420)]
    [InlineData(WindowMode.DockClaudeLeft, 120, 1500, 400, 1220)]
    [InlineData(WindowMode.DockClaudeLeft, 0, 1500, 400, 1100)]
    [InlineData(WindowMode.DockClaudeLeft, -280, 1500, 400, 820)]
    public void A_window_without_room_gives_up_what_is_missing_and_its_far_edge_stays(WindowMode mode, int x, int width, int expectedLeft, int expectedWidth)
    {
        (Rectangle claude, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, new Rectangle(x, 40, width, 900), false, null, Area, 400, MinWidth);

        Assert.Equal(new Rectangle(expectedLeft, 40, expectedWidth, 900), claude);
        Assert.Equal(new ClaudeRoom(width, expectedWidth), room);
        Assert.Equal(new Rectangle(mode == WindowMode.DockClaudeRight ? 1520 : 0, 40, 400, 900), ClaudeStrip.Beside(mode, claude, 400));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1000, 1100, 1000)]
    [InlineData(WindowMode.DockClaudeRight, 1279, 641, 1279)]
    [InlineData(WindowMode.DockClaudeLeft, -180, 1100, 280)]
    [InlineData(WindowMode.DockClaudeLeft, 0, 641, 1)]
    public void A_window_never_gets_narrower_than_the_limit(WindowMode mode, int x, int width, int expectedLeft)
    {
        (Rectangle claude, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, new Rectangle(x, 40, width, 900), false, null, Area, 400, MinWidth);

        Assert.Equal(new Rectangle(expectedLeft, 40, MinWidth, 900), claude);
        Assert.Equal(new ClaudeRoom(width, MinWidth), room);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1400, 500)]
    [InlineData(WindowMode.DockClaudeRight, 1200, 640)]
    [InlineData(WindowMode.DockClaudeLeft, 20, 500)]
    [InlineData(WindowMode.DockClaudeLeft, 80, 640)]
    public void A_window_at_the_limit_or_narrower_keeps_its_width(WindowMode mode, int x, int width)
    {
        var claude = new Rectangle(x, 40, width, 900);

        Assert.Equal((claude, (ClaudeRoom?)null), ClaudeStrip.MakeRoom(mode, claude, false, null, Area, 400, MinWidth));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 0, 0)]
    [InlineData(WindowMode.DockClaudeLeft, 700, 420)]
    public void Moved_to_a_place_with_room_a_narrowed_window_gets_its_own_width_back(WindowMode mode, int x, int expectedLeft)
    {
        (Rectangle claude, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, new Rectangle(x, 60, 1220, 900), false, new ClaudeRoom(1500, 1220), Area, 400, MinWidth);

        Assert.Equal(new Rectangle(expectedLeft, 60, 1500, 900), claude);
        Assert.Null(room);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 200, 200)]
    [InlineData(WindowMode.DockClaudeLeft, 500, 400)]
    public void Moved_to_a_place_without_room_a_narrowed_window_still_has_its_own_width_kept(WindowMode mode, int x, int expectedLeft)
    {
        (Rectangle claude, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, new Rectangle(x, 60, 1220, 900), false, new ClaudeRoom(1500, 1220), Area, 400, MinWidth);

        Assert.Equal(new Rectangle(expectedLeft, 60, 1320, 900), claude);
        Assert.Equal(new ClaudeRoom(1500, 1320), room);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 300, 300)]
    [InlineData(WindowMode.DockClaudeLeft, 320, 620)]
    public void Resized_while_narrowed_the_new_width_is_the_windows_own(WindowMode mode, int widerX, int narrowerX)
    {
        var room = new ClaudeRoom(1500, 1220);
        var narrower = new Rectangle(narrowerX, 40, 1000, 900);

        Assert.Equal(new ClaudeRoom(1300, 1220), ClaudeStrip.MakeRoom(mode, new Rectangle(widerX, 40, 1300, 900), false, room, Area, 400, MinWidth).Room);
        Assert.Equal((narrower, (ClaudeRoom?)null), ClaudeStrip.MakeRoom(mode, narrower, false, room, Area, 400, MinWidth));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, false)]
    [InlineData(WindowMode.DockClaudeLeft, false)]
    [InlineData(WindowMode.DockClaudeRight, true)]
    [InlineData(WindowMode.DockClaudeLeft, true)]
    public void Asked_again_after_it_made_room_the_window_stays_where_it_is(WindowMode mode, bool isMaximized)
    {
        foreach (Rectangle area in new[] { Area, new Rectangle(-2560, -200, 2560, 1400) })
        {
            foreach ((Rectangle claude, ClaudeRoom? room) in Sweep(area))
            {
                foreach (int width in new[] { 220, 400, 960 })
                {
                    (Rectangle Claude, ClaudeRoom? Room) once = ClaudeStrip.MakeRoom(mode, claude, isMaximized, room, area, width, MinWidth);

                    Assert.Equal(once, ClaudeStrip.MakeRoom(mode, once.Claude, isMaximized, once.Room, area, width, MinWidth));
                }
            }
        }
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight)]
    [InlineData(WindowMode.DockClaudeLeft)]
    public void Wherever_it_is_the_far_edge_stays_and_the_strip_fits_unless_the_limit_is_reached(WindowMode mode)
    {
        bool isRight = mode == WindowMode.DockClaudeRight;
        foreach ((Rectangle claude, ClaudeRoom? room) in Sweep(Area))
        {
            (Rectangle made, ClaudeRoom? given) = ClaudeStrip.MakeRoom(mode, claude, false, room, Area, 400, MinWidth);
            Rectangle strip = ClaudeStrip.Beside(mode, made, 400);

            Assert.Equal((claude.Top, claude.Height), (made.Top, made.Height));
            Assert.Equal(isRight ? claude.Left : claude.Right, isRight ? made.Left : made.Right);
            Assert.True((isRight ? strip.Right <= Area.Right : strip.Left >= Area.Left) || made.Width <= MinWidth, $"{claude} {room} became {made}");
            Assert.Equal(room?.Own ?? claude.Width, given?.Own ?? made.Width);
        }
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 0, 0)]
    [InlineData(WindowMode.DockClaudeLeft, 400, 700)]
    public void A_maximized_window_is_as_wide_as_the_work_area_less_the_strip(WindowMode mode, int expectedLeft, int narrowerLeft)
    {
        var room = new ClaudeRoom(1500, 1220);
        var expected = new Rectangle(expectedLeft, 0, 1520, 1040);

        // As wide as the area, narrowed for this strip already, and narrowed for a wider one.
        foreach (Rectangle claude in new[] { Area, expected, new Rectangle(narrowerLeft, 0, 1220, 1040) })
        {
            Assert.Equal((expected, (ClaudeRoom?)null), ClaudeStrip.MakeRoom(mode, claude, true, null, Area, 400, MinWidth));
            Assert.Equal((expected, (ClaudeRoom?)room), ClaudeStrip.MakeRoom(mode, claude, true, room, Area, 400, MinWidth));
        }
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 0)]
    [InlineData(WindowMode.DockClaudeLeft, 260)]
    public void A_maximized_window_never_gets_narrower_than_the_limit(WindowMode mode, int expectedLeft)
    {
        var small = new Rectangle(0, 0, 900, 1040);

        Assert.Equal((new Rectangle(expectedLeft, 0, MinWidth, 1040), (ClaudeRoom?)null), ClaudeStrip.MakeRoom(mode, small, true, null, small, 400, MinWidth));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 3000, 3000, 1080, 1920)]
    [InlineData(WindowMode.DockClaudeLeft, 2000, 2320, 980, 2320)]
    public void The_work_areas_own_origin_counts(WindowMode mode, int x, int expectedLeft, int expectedWidth, int expectedMaximizedLeft)
    {
        var area = new Rectangle(1920, -200, 2560, 1400);

        (Rectangle claude, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, new Rectangle(x, -100, 1300, 1000), false, null, area, 400, MinWidth);
        (Rectangle maximized, _) = ClaudeStrip.MakeRoom(mode, area, true, null, area, 400, MinWidth);

        Assert.Equal(new Rectangle(expectedLeft, -100, expectedWidth, 1000), claude);
        Assert.Equal(new ClaudeRoom(1300, expectedWidth), room);
        Assert.Equal(new Rectangle(expectedMaximizedLeft, -200, 2160, 1400), maximized);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight)]
    [InlineData(WindowMode.DockClaudeLeft)]
    public void An_unmoved_window_gets_back_exactly_what_it_gave(WindowMode mode)
    {
        foreach ((Rectangle claude, _) in Sweep(Area))
        {
            (Rectangle made, ClaudeRoom? room) = ClaudeStrip.MakeRoom(mode, claude, false, null, Area, 400, MinWidth);

            Assert.Equal(claude, ClaudeStrip.GiveBack(mode, made, false, room, Area));
        }
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 50)]
    [InlineData(WindowMode.DockClaudeLeft, -230)]
    public void A_moved_window_gets_its_own_width_back_at_its_new_place(WindowMode mode, int expectedLeft)
    {
        Rectangle own = ClaudeStrip.GiveBack(mode, new Rectangle(50, 70, 1220, 900), false, new ClaudeRoom(1500, 1220), Area);

        Assert.Equal(new Rectangle(expectedLeft, 70, 1500, 900), own);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1218)]
    [InlineData(WindowMode.DockClaudeRight, 1219)]
    [InlineData(WindowMode.DockClaudeRight, 1221)]
    [InlineData(WindowMode.DockClaudeRight, 1222)]
    [InlineData(WindowMode.DockClaudeLeft, 1218)]
    [InlineData(WindowMode.DockClaudeLeft, 1219)]
    [InlineData(WindowMode.DockClaudeLeft, 1221)]
    [InlineData(WindowMode.DockClaudeLeft, 1222)]
    public void A_width_up_to_two_pixels_off_still_counts_as_the_one_that_was_left(WindowMode mode, int width)
    {
        var claude = new Rectangle(300, 70, width, 900);
        var room = new ClaudeRoom(1500, 1220);
        int ownLeft = mode == WindowMode.DockClaudeRight ? 300 : 300 + width - 1500;

        Assert.Equal(new Rectangle(ownLeft, 70, 1500, 900), ClaudeStrip.GiveBack(mode, claude, false, room, Area));
        Assert.Equal(1500, ClaudeStrip.MakeRoom(mode, claude, false, room, Area, 960, MinWidth).Room?.Own);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1217)]
    [InlineData(WindowMode.DockClaudeRight, 1223)]
    [InlineData(WindowMode.DockClaudeLeft, 1217)]
    [InlineData(WindowMode.DockClaudeLeft, 1223)]
    public void A_window_of_another_width_or_with_nothing_given_up_stays_as_it_is(WindowMode mode, int width)
    {
        var claude = new Rectangle(300, 70, width, 900);
        var room = new ClaudeRoom(1500, 1220);

        Assert.Equal(claude, ClaudeStrip.GiveBack(mode, claude, false, room, Area));
        Assert.Equal(claude, ClaudeStrip.GiveBack(mode, claude, false, null, Area));
        Assert.Equal(width, ClaudeStrip.MakeRoom(mode, claude, false, room, Area, 960, MinWidth).Room?.Own);
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1920)]
    [InlineData(WindowMode.DockClaudeLeft, 2320)]
    public void A_maximized_window_fills_the_work_areas_width_again(WindowMode mode, int x)
    {
        var area = new Rectangle(1920, -200, 2560, 1400);
        var claude = new Rectangle(x, -200, 2160, 1400);

        Assert.Equal(area, ClaudeStrip.GiveBack(mode, claude, true, null, area));
        Assert.Equal(area, ClaudeStrip.GiveBack(mode, claude, true, new ClaudeRoom(1500, 1220), area));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 100)]
    [InlineData(WindowMode.DockClaudeLeft, 300)]
    public void With_another_width_the_edge_away_from_the_strip_stays(WindowMode mode, int expectedLeft)
    {
        Assert.Equal(new Rectangle(expectedLeft, 50, 600, 700), ClaudeStrip.WithWidth(mode, new Rectangle(100, 50, 800, 700), 600));
    }

    [Theory]
    [InlineData(WindowMode.Float)]
    [InlineData(WindowMode.DockRight)]
    [InlineData(WindowMode.DockLeft)]
    public void A_window_not_docked_to_Claude_has_no_place_beside_it(WindowMode mode)
    {
        var claude = new Rectangle(300, 40, 1220, 900);
        var room = new ClaudeRoom(1500, 1220);

        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.Beside(mode, claude, 400));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.WithWidth(mode, claude, 400));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.MakeRoom(mode, claude, false, null, Area, 400, MinWidth));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.MakeRoom(mode, claude, false, room, Area, 400, MinWidth));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.MakeRoom(mode, Area, true, null, Area, 400, MinWidth));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.GiveBack(mode, claude, false, room, Area));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.GiveBack(mode, claude, false, null, Area));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.GiveBack(mode, claude with { Width = 1300 }, false, room, Area));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.GiveBack(mode, Area, true, null, Area));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClaudeStrip.GiveBack(mode, Area, true, room, Area));
    }

    // Places and widths in and around the area: with nothing given up, and narrowed by 300 pixels.
    private static IEnumerable<(Rectangle Claude, ClaudeRoom? Room)> Sweep(Rectangle area)
    {
        for (int x = area.Left - 500; x <= area.Right; x += 70)
        {
            for (int width = 400; width <= 2200; width += 90)
            {
                var claude = new Rectangle(x, area.Top + 40, width, 900);
                yield return (claude, null);
                yield return (claude, new ClaudeRoom(width + 300, width));
            }
        }
    }
}
