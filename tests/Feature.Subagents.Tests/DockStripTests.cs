using System;
using System.Drawing;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="DockStrip"/>: the strip's width at any dpi, and its place at an edge.</summary>
public sealed class DockStripTests
{
    [Theory]
    [InlineData(null, 96, 400)]
    [InlineData(null, 109, 454)]
    [InlineData(null, 144, 600)]
    [InlineData(null, 192, 800)]
    [InlineData(300, 96, 300)]
    [InlineData(300, 109, 341)]
    [InlineData(300, 120, 375)]
    [InlineData(300, 192, 600)]
    public void The_width_is_the_kept_one_or_400_at_the_monitors_dpi(int? kept, int dpi, int expected)
    {
        Assert.Equal(expected, DockStrip.Width(kept, dpi, 1920));
    }

    [Theory]
    [InlineData(219, 96, 220)]
    [InlineData(220, 96, 220)]
    [InlineData(221, 96, 221)]
    [InlineData(100, 109, 250)]
    [InlineData(100, 192, 440)]
    [InlineData(0, 96, 220)]
    [InlineData(-300, 96, 220)]
    [InlineData(int.MinValue, 192, 440)]
    public void A_width_kept_too_small_becomes_220_at_the_monitors_dpi(int kept, int dpi, int expected)
    {
        Assert.Equal(expected, DockStrip.Width(kept, dpi, 1920));
    }

    [Theory]
    [InlineData(959, 96, 959)]
    [InlineData(960, 96, 960)]
    [InlineData(961, 96, 960)]
    [InlineData(900, 109, 960)]
    [InlineData(int.MaxValue, 96, 960)]
    [InlineData(int.MaxValue, 192, 960)]
    public void A_width_kept_too_large_becomes_half_the_monitor(int kept, int dpi, int expected)
    {
        Assert.Equal(expected, DockStrip.Width(kept, dpi, 1920));
    }

    [Theory]
    [InlineData(null, 96, 400, 200)]
    [InlineData(100, 96, 400, 200)]
    [InlineData(int.MaxValue, 96, 400, 200)]
    [InlineData(null, 192, 800, 400)]
    public void On_a_monitor_too_narrow_for_both_limits_half_of_it_wins(int? kept, int dpi, int monitorWidth, int expected)
    {
        Assert.Equal(expected, DockStrip.Width(kept, dpi, monitorWidth));
    }

    [Theory]
    [InlineData(300, 109, 1920, 300)]
    [InlineData(249, 109, 1920, 250)]
    [InlineData(250, 109, 1920, 250)]
    [InlineData(960, 109, 1920, 960)]
    [InlineData(961, 109, 1920, 960)]
    [InlineData(0, 96, 1920, 220)]
    [InlineData(-5, 96, 1920, 220)]
    [InlineData(int.MaxValue, 96, 1920, 960)]
    [InlineData(300, 96, 400, 200)]
    public void The_limits_hold_a_width_in_screen_pixels(int width, int dpi, int monitorWidth, int expected)
    {
        Assert.Equal(expected, DockStrip.Limit(width, dpi, monitorWidth));
    }

    [Theory]
    [InlineData(300, 96, 300)]
    [InlineData(454, 109, 400)]
    [InlineData(341, 109, 300)]
    [InlineData(600, 144, 400)]
    [InlineData(800, 192, 400)]
    public void A_width_is_kept_in_pixels_at_96_dpi(int width, int dpi, int expected)
    {
        Assert.Equal(expected, DockStrip.Kept(width, dpi));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(109)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(168)]
    [InlineData(192)]
    [InlineData(240)]
    public void Every_width_within_the_limits_is_kept_the_same_again_and_again(int dpi)
    {
        const int monitorWidth = 2560;
        for (int width = DockStrip.Limit(0, dpi, monitorWidth); width <= monitorWidth / 2; width++)
        {
            int kept = DockStrip.Kept(width, dpi);
            int shown = DockStrip.Width(kept, dpi, monitorWidth);

            Assert.Equal(kept, DockStrip.Kept(shown, dpi));
        }
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080, 1520)]
    [InlineData(-1920, -200, 1920, 1080, -400)]
    [InlineData(5760, 300, 2560, 1440, 7920)]
    public void Docked_right_the_strip_ends_at_the_areas_right_edge(int x, int y, int width, int height, int expectedLeft)
    {
        Rectangle strip = DockStrip.AtEdge(WindowMode.DockRight, new Rectangle(x, y, width, height), 400);

        Assert.Equal(new Rectangle(expectedLeft, y, 400, height), strip);
    }

    [Theory]
    [InlineData(0, 0, 1920, 1080)]
    [InlineData(-1920, -200, 1920, 1080)]
    [InlineData(5760, 300, 2560, 1440)]
    public void Docked_left_the_strip_starts_at_the_areas_left_edge(int x, int y, int width, int height)
    {
        Rectangle strip = DockStrip.AtEdge(WindowMode.DockLeft, new Rectangle(x, y, width, height), 400);

        Assert.Equal(new Rectangle(x, y, 400, height), strip);
    }

    [Fact]
    public void In_an_area_of_another_width_the_outer_edge_holds()
    {
        Rectangle right = Rectangle.FromLTRB(1520, 0, 1860, 1040);
        Rectangle left = Rectangle.FromLTRB(60, 0, 400, 1040);

        Assert.Equal(Rectangle.FromLTRB(1460, 0, 1860, 1040), DockStrip.AtEdge(WindowMode.DockRight, right, 400));
        Assert.Equal(Rectangle.FromLTRB(60, 0, 460, 1040), DockStrip.AtEdge(WindowMode.DockLeft, left, 400));
        Assert.Equal(Rectangle.FromLTRB(1610, 0, 1860, 1040), DockStrip.AtEdge(WindowMode.DockRight, right, 250));
        Assert.Equal(Rectangle.FromLTRB(60, 0, 310, 1040), DockStrip.AtEdge(WindowMode.DockLeft, left, 250));
    }

    [Theory]
    [InlineData(WindowMode.Float)]
    [InlineData(WindowMode.DockClaudeRight)]
    [InlineData(WindowMode.DockClaudeLeft)]
    public void A_window_not_docked_to_the_screen_has_no_edge(WindowMode mode)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DockStrip.AtEdge(mode, new Rectangle(0, 0, 1920, 1080), 400));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-96)]
    public void A_dpi_that_is_not_positive_throws(int dpi)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DockStrip.Width(300, dpi, 1920));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockStrip.Width(null, dpi, 1920));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockStrip.Limit(300, dpi, 1920));
        Assert.Throws<ArgumentOutOfRangeException>(() => DockStrip.Kept(300, dpi));
    }
}
