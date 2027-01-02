using System;
using Feature.CodexRuns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Feature.CodexRuns.Tests;

/// <summary>CodexRunsServices.AddCodexRuns: the registration contract.</summary>
public sealed class CodexRunsServicesTests
{
    [Fact]
    public void Null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() => CodexRunsServices.AddCodexRuns(null!, new CodexRunsOptions()));
        Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddCodexRuns(null!));
    }

    [Fact]
    public void Registration_returns_the_services_for_chaining()
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddCodexRuns(new CodexRunsOptions()));
    }

    [Fact]
    public void The_reader_is_a_singleton()
    {
        using ServiceProvider provider = new ServiceCollection().AddCodexRuns(new CodexRunsOptions()).BuildServiceProvider();

        Assert.Same(provider.GetRequiredService<ICodexRuns>(), provider.GetRequiredService<ICodexRuns>());
    }

    [Fact]
    public void Nothing_is_read_before_the_first_call()
    {
        var fx = CodexFixture.Create();
        ICodexRuns runs = fx.Reader();

        fx.WriteJobs(fx.Job());
        fx.WriteLaunches(CodexFixture.Launch(fx.Start));

        Assert.Equal("Fix the login", Assert.Single(runs.Read(fx.Now)).Title);
    }
}
