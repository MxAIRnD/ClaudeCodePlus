using System;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="BoardFont"/>: the points of each font size, at any dpi.</summary>
public sealed class BoardFontTests
{
    [Theory]
    [InlineData(FontSize.Small, 9f)]
    [InlineData(FontSize.Medium, 10.5f)]
    [InlineData(FontSize.Large, 12f)]
    [InlineData(FontSize.ExtraLarge, 13.5f)]
    public void Each_size_has_its_points_for_the_usual_system_font(FontSize size, float expected)
    {
        Assert.Equal(expected, BoardFont.Points(size, 9f, 96, 96));
        Assert.Equal(expected, BoardFont.Points(size, 9f, 109, 109));
    }

    [Theory]
    [InlineData(8.25f)]
    [InlineData(9f)]
    [InlineData(9.75f)]
    [InlineData(11.3f)]
    public void Small_is_the_system_font_itself(float systemPoints)
    {
        Assert.Equal(systemPoints, BoardFont.Points(FontSize.Small, systemPoints, 96, 96));
        Assert.Equal(systemPoints, BoardFont.Points(FontSize.Small, systemPoints, 109, 109));
    }

    [Theory]
    [InlineData(FontSize.Small, 192, 96, 18f)]
    [InlineData(FontSize.ExtraLarge, 192, 96, 27f)]
    [InlineData(FontSize.ExtraLarge, 144, 96, 20.25f)]
    [InlineData(FontSize.Large, 96, 192, 6f)]
    public void On_a_monitor_of_another_dpi_the_points_follow_it(FontSize size, int dpi, int systemDpi, float expected)
    {
        Assert.Equal(expected, BoardFont.Points(size, 9f, dpi, systemDpi));
    }

    [Fact]
    public void An_undefined_size_is_the_small_one()
    {
        Assert.Equal(9f, BoardFont.Points((FontSize)99, 9f, 96, 96));
    }

    [Fact]
    public void A_size_or_dpi_that_is_not_positive_throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BoardFont.Points(FontSize.Small, 0f, 96, 96));
        Assert.Throws<ArgumentOutOfRangeException>(() => BoardFont.Points(FontSize.Small, 9f, 0, 96));
        Assert.Throws<ArgumentOutOfRangeException>(() => BoardFont.Points(FontSize.Small, 9f, 96, -96));
    }
}
