using System;
using System.IO;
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

    [Theory]
    [InlineData(WindowMode.DockRight)]
    [InlineData(WindowMode.DockLeft)]
    public void A_window_kept_docked_is_constructed_hidden_and_without_a_handle(WindowMode mode)
    {
        string file = Path.Combine(TestFolder.Create(), "subagents-window.json");
        Assert.True((WindowSettings.Default with { Mode = mode, DockWidth = 300 }).Save(file));

        using var window = new SubagentsForm(new SubagentsOptions { FeedRoot = null, DesktopSessionsRoot = null, SettingsFile = file });

        Assert.False(window.Visible);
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
