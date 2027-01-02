using System;
using System.Drawing;
using System.IO;
using Feature.CodexRuns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Feature.Subagents.Tests;

/// <summary>
/// The module's registration: what a consumer gets from <see cref="SubagentsServices.AddSubagents"/>.
/// The window is constructed with nothing to read and never shown.
/// </summary>
public sealed class SubagentsServicesTests
{
    [Fact]
    public void The_window_resolves_with_the_options()
    {
        var options = new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = null };
        using ServiceProvider provider = new ServiceCollection().AddSubagents(options).BuildServiceProvider();

        using SubagentsForm first = provider.GetRequiredService<SubagentsForm>();
        using SubagentsForm second = provider.GetRequiredService<SubagentsForm>();

        Assert.NotSame(first, second);
        Assert.Same(options, provider.GetRequiredService<SubagentsOptions>());
        Assert.False(first.Visible);
        Assert.True(first.TopMost);
        Assert.False(first.ShowInTaskbar);
    }

    [Fact]
    public void The_window_resolves_with_the_runs_of_Codex_registered_too()
    {
        using ServiceProvider provider = new ServiceCollection()
            .AddCodexRuns(new CodexRunsOptions())
            .AddSubagents(new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = null })
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        using SubagentsForm window = provider.GetRequiredService<SubagentsForm>();

        Assert.False(window.Visible);
        Assert.False(window.IsHandleCreated);
    }

    [Theory]
    [InlineData(WindowMode.DockRight)]
    [InlineData(WindowMode.DockLeft)]
    [InlineData(WindowMode.DockClaudeRight)]
    [InlineData(WindowMode.DockClaudeLeft)]
    public void A_window_kept_docked_is_constructed_hidden_and_without_a_handle(WindowMode mode)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        Assert.True((WindowSettings.Default with { Mode = mode, DockWidth = 300 }).Save(file));

        using var window = new SubagentsForm(new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = file });

        Assert.False(window.Visible);
        Assert.False(window.IsHandleCreated);
    }

    [Theory]
    [InlineData(WindowMode.Float, true)]
    [InlineData(WindowMode.DockRight, true)]
    [InlineData(WindowMode.DockLeft, true)]
    [InlineData(WindowMode.DockClaudeRight, false)]
    [InlineData(WindowMode.DockClaudeLeft, false)]
    public void Only_a_window_kept_docked_to_Claude_is_not_on_top_of_the_others(WindowMode mode, bool isTopMost)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        Assert.True((WindowSettings.Default with { Mode = mode, DockWidth = 300 }).Save(file));

        using var window = new SubagentsForm(new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = file });

        Assert.Equal(isTopMost, window.TopMost);
    }

    [Theory]
    [InlineData(FontSize.Small)]
    [InlineData(FontSize.Medium)]
    [InlineData(FontSize.Large)]
    [InlineData(FontSize.ExtraLarge)]
    public void A_window_starts_with_the_font_size_kept(FontSize size)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        Assert.True((WindowSettings.Default with { FontSize = size }).Save(file));

        using var window = new SubagentsForm(new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = file });

        Font system = SystemFonts.MessageBoxFont!;
        Assert.Equal(system.FontFamily.Name, window.Font.FontFamily.Name);
        Assert.Equal(BoardFont.Points(size, system.SizeInPoints, 96, 96), window.Font.SizeInPoints);
        Assert.False(window.IsHandleCreated);
    }

    [Fact]
    public void Registration_returns_the_services_for_chaining()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddSubagents(new SubagentsOptions()));
    }

    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => SubagentsServices.AddSubagents(null!, new SubagentsOptions()));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddSubagents(null!));
        Assert.Throws<ArgumentNullException>(() => new SubagentsForm(null!));
    }
}
