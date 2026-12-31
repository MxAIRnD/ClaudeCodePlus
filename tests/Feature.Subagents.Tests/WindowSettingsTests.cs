using System;
using System.Drawing;
using System.IO;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>Black-box behavior of <see cref="WindowSettings"/>: its file, and where the window goes.</summary>
public sealed class WindowSettingsTests
{
    private static readonly Rectangle First = new(0, 0, 1920, 1040);
    private static readonly Rectangle Second = new(1920, 0, 1280, 984);
    private static readonly Size Fallback = new(400, 360);

    private static readonly WindowSettings Full = new(-1200, 80, 420, 360, true, 1798675104425);

    [Fact]
    public void Settings_read_back_equal_nulls_included()
    {
        Assert.Equal(Full, WindowSettings.Parse(Full.ToJson()));
        Assert.Equal(WindowSettings.Default, WindowSettings.Parse(WindowSettings.Default.ToJson()));
        var partial = new WindowSettings(null, 5, null, 7, false, 1);
        Assert.Equal(partial, WindowSettings.Parse(partial.ToJson()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"x":"5","y":1.5,"width":null,"height":[],"isCollapsed":"true","clearedAt":"9"}""")]
    public void Malformed_text_and_differently_typed_fields_read_as_the_default(string json)
    {
        Assert.Equal(WindowSettings.Default, WindowSettings.Parse(json));
    }

    [Theory]
    [InlineData(WindowMode.Float, null)]
    [InlineData(WindowMode.Float, 300)]
    [InlineData(WindowMode.DockRight, 300)]
    [InlineData(WindowMode.DockLeft, 512)]
    [InlineData(WindowMode.DockRight, null)]
    [InlineData(WindowMode.DockClaudeRight, 300)]
    [InlineData(WindowMode.DockClaudeRight, null)]
    [InlineData(WindowMode.DockClaudeLeft, 512)]
    public void The_docking_reads_back_equal_from_text_and_file(WindowMode mode, int? dockWidth)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        WindowSettings kept = Full with { Mode = mode, DockWidth = dockWidth };

        Assert.Equal(kept, WindowSettings.Parse(kept.ToJson()));
        Assert.True(kept.Save(file));
        Assert.Equal(kept, WindowSettings.Load(file));
    }

    [Fact]
    public void A_file_written_before_docking_loads_floating_with_all_it_had()
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        File.WriteAllText(file, """{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425}""");

        WindowSettings settings = WindowSettings.Load(file);

        Assert.Equal(WindowMode.Float, settings.Mode);
        Assert.Null(settings.DockWidth);
        Assert.Equal(Full, settings);
    }

    [Theory]
    [InlineData("\"dockTop\"")]
    [InlineData("\"\"")]
    [InlineData("\"DockRight\"")]
    [InlineData("\"DOCKLEFT\"")]
    [InlineData("\"DockClaudeRight\"")]
    [InlineData("\"dockClaude\"")]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[\"dockRight\"]")]
    [InlineData("{}")]
    public void An_unknown_mode_reads_as_floating_and_the_rest_survives(string mode)
    {
        string json = $$"""{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":{{mode}},"dockWidth":300}""";

        Assert.Equal(Full with { DockWidth = 300 }, WindowSettings.Parse(json));
    }

    [Theory]
    [InlineData("\"300\"")]
    [InlineData("300.5")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[300]")]
    [InlineData("{}")]
    public void A_differently_typed_dock_width_reads_as_none_and_the_rest_survives(string dockWidth)
    {
        string json = $$"""{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":"dockLeft","dockWidth":{{dockWidth}}}""";

        Assert.Equal(Full with { Mode = WindowMode.DockLeft }, WindowSettings.Parse(json));
    }

    [Theory]
    [InlineData(WindowMode.DockClaudeRight, 1500, 1220)]
    [InlineData(WindowMode.DockClaudeLeft, 1, 1)]
    [InlineData(WindowMode.Float, int.MaxValue, 640)]
    public void What_Claudes_window_gave_up_reads_back_equal_from_text_and_file(WindowMode mode, int own, int left)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        WindowSettings kept = Full with { Mode = mode, DockWidth = 300, ClaudeRoom = new ClaudeRoom(own, left) };

        Assert.Equal(kept, WindowSettings.Parse(kept.ToJson()));
        Assert.True(kept.Save(file));
        Assert.Equal(kept, WindowSettings.Load(file));
    }

    [Theory]
    [InlineData("dockClaudeRight", WindowMode.DockClaudeRight)]
    [InlineData("dockClaudeLeft", WindowMode.DockClaudeLeft)]
    public void The_file_names_the_docking_to_Claude_and_what_its_window_gave_up(string name, WindowMode mode)
    {
        string json = $$"""{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":"{{name}}","dockWidth":300,"claudeOwnWidth":1500,"claudeLeftWidth":1220}""";

        Assert.Equal(Full with { Mode = mode, DockWidth = 300, ClaudeRoom = new ClaudeRoom(1500, 1220) }, WindowSettings.Parse(json));
    }

    [Theory]
    [InlineData("\"claudeOwnWidth\":1500")]
    [InlineData("\"claudeLeftWidth\":1220")]
    [InlineData("\"claudeOwnWidth\":1500,\"claudeLeftWidth\":null")]
    [InlineData("\"claudeOwnWidth\":0,\"claudeLeftWidth\":1220")]
    [InlineData("\"claudeOwnWidth\":1500,\"claudeLeftWidth\":0")]
    [InlineData("\"claudeOwnWidth\":-1500,\"claudeLeftWidth\":1220")]
    [InlineData("\"claudeOwnWidth\":1500,\"claudeLeftWidth\":-1220")]
    [InlineData("\"claudeOwnWidth\":\"1500\",\"claudeLeftWidth\":1220")]
    [InlineData("\"claudeOwnWidth\":1500,\"claudeLeftWidth\":\"1220\"")]
    [InlineData("\"claudeOwnWidth\":1500.5,\"claudeLeftWidth\":1220")]
    public void Without_two_positive_numbers_nothing_was_given_up_and_the_rest_survives(string fields)
    {
        string json = $$"""{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":"dockClaudeRight","dockWidth":300,{{fields}}}""";

        Assert.Equal(Full with { Mode = WindowMode.DockClaudeRight, DockWidth = 300 }, WindowSettings.Parse(json));
    }

    [Fact]
    public void A_file_written_before_docking_to_Claude_loads_with_all_it_had()
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        File.WriteAllText(file, """{"x":2054,"y":64,"width":550,"height":641,"isCollapsed":false,"clearedAt":0,"mode":"dockRight","dockWidth":484}""");

        WindowSettings settings = WindowSettings.Load(file);

        Assert.Null(settings.ClaudeRoom);
        Assert.Equal(new WindowSettings(2054, 64, 550, 641, false, 0, WindowMode.DockRight, 484), settings);
    }

    [Theory]
    [InlineData(FontSize.Small, "small")]
    [InlineData(FontSize.Medium, "medium")]
    [InlineData(FontSize.Large, "large")]
    [InlineData(FontSize.ExtraLarge, "extraLarge")]
    public void The_font_size_reads_back_equal_from_text_and_file(FontSize size, string name)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        WindowSettings kept = Full with { Mode = WindowMode.DockLeft, DockWidth = 300, FontSize = size };

        Assert.Contains($"\"fontSize\":\"{name}\"", kept.ToJson());
        Assert.Equal(kept, WindowSettings.Parse(kept.ToJson()));
        Assert.True(kept.Save(file));
        Assert.Equal(kept, WindowSettings.Load(file));
    }

    [Fact]
    public void A_file_written_before_the_font_sizes_loads_small_with_all_it_had()
    {
        const string json = """{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":"dockRight","dockWidth":300}""";

        WindowSettings settings = WindowSettings.Parse(json);

        Assert.Equal(FontSize.Small, settings.FontSize);
        Assert.Equal(Full with { Mode = WindowMode.DockRight, DockWidth = 300 }, settings);
    }

    [Theory]
    [InlineData("\"huge\"")]
    [InlineData("\"\"")]
    [InlineData("\"Large\"")]
    [InlineData("\"extralarge\"")]
    [InlineData("2")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[\"large\"]")]
    [InlineData("{}")]
    public void An_unknown_font_size_reads_as_small_and_the_rest_survives(string size)
    {
        string json = $$"""{"x":-1200,"y":80,"width":420,"height":360,"isCollapsed":true,"clearedAt":1798675104425,"mode":"dockLeft","dockWidth":300,"fontSize":{{size}}}""";

        Assert.Equal(Full with { Mode = WindowMode.DockLeft, DockWidth = 300 }, WindowSettings.Parse(json));
    }

    [Fact]
    public void The_bounds_need_all_four_numbers_and_a_positive_size()
    {
        Assert.Equal(new Rectangle(-1200, 80, 420, 360), Full.Bounds);
        Assert.Null(WindowSettings.Default.Bounds);
        Assert.Null((Full with { X = null }).Bounds);
        Assert.Null((Full with { Y = null }).Bounds);
        Assert.Null((Full with { Width = null }).Bounds);
        Assert.Null((Full with { Height = null }).Bounds);
        Assert.Null((Full with { Width = 0 }).Bounds);
        Assert.Null((Full with { Height = -1 }).Bounds);
    }

    [Fact]
    public void Saved_settings_load_again_and_a_missing_file_loads_the_default()
    {
        string file = Path.Combine(TestFolder.Create(), "new", "subagents-window.json");

        Assert.Equal(WindowSettings.Default, WindowSettings.Load(file));
        Assert.True(Full.Save(file));
        Assert.Equal(Full, WindowSettings.Load(file));
        Assert.True(WindowSettings.Default.Save(file));
        Assert.Equal(WindowSettings.Default, WindowSettings.Load(file));
    }

    [Fact]
    public void Without_a_path_or_with_an_unwritable_one_nothing_is_kept()
    {
        string folder = TestFolder.Create();

        Assert.Equal(WindowSettings.Default, WindowSettings.Load(null));
        Assert.False(Full.Save(null));
        Assert.Equal(WindowSettings.Default, WindowSettings.Load(folder));
        Assert.False(Full.Save(folder));
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(2000, 50)]
    [InlineData(1840, 0)]
    [InlineData(-320, 500)]
    [InlineData(100, 1030)]
    [InlineData(100, -20)]
    public void A_saved_place_whose_title_strip_can_be_reached_is_kept(int x, int y)
    {
        var saved = new Rectangle(x, y, 400, 300);

        Assert.Equal(saved, WindowSettings.Place(saved, new[] { First, Second }, Fallback, 24));
    }

    [Theory]
    [InlineData(-321, 500)]
    [InlineData(3121, 500)]
    [InlineData(100, 1031)]
    [InlineData(100, -21)]
    [InlineData(100, 1040)]
    [InlineData(100, -200)]
    [InlineData(9000, 9000)]
    public void A_saved_place_out_of_reach_goes_to_the_first_areas_lower_right_corner(int x, int y)
    {
        Rectangle place = WindowSettings.Place(new Rectangle(x, y, 400, 300), new[] { First, Second }, Fallback, 24);

        Assert.Equal(new Rectangle(1920 - 400 - 24, 1040 - 360 - 24, 400, 360), place);
    }

    [Fact]
    public void With_nothing_saved_the_corner_of_the_first_area_counts_its_own_origin()
    {
        Assert.Equal(new Rectangle(1920 + 1280 - 410, 984 - 370, 400, 360), WindowSettings.Place(null, new[] { Second, First }, Fallback, 10));
    }

    [Fact]
    public void Without_any_working_area_the_window_goes_to_100_100()
    {
        var expected = new Rectangle(100, 100, 400, 360);

        Assert.Equal(expected, WindowSettings.Place(null, Array.Empty<Rectangle>(), Fallback, 24));
        Assert.Equal(expected, WindowSettings.Place(new Rectangle(5, 5, 400, 300), Array.Empty<Rectangle>(), Fallback, 24));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => WindowSettings.Parse(null!));
        Assert.Throws<ArgumentNullException>(() => WindowSettings.Place(null, null!, Fallback, 24));
    }
}
