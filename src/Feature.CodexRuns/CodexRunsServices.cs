using System;
using Microsoft.Extensions.DependencyInjection;

namespace Feature.CodexRuns;

/// <summary>Registration of the module in a service collection.</summary>
public static class CodexRunsServices
{
    /// <summary>
    /// Registers <see cref="ICodexRuns"/> as a singleton that reads the files
    /// <paramref name="options"/> names. Nothing is read until the first call. Throws
    /// <see cref="ArgumentNullException"/> for a null argument. Returns
    /// <paramref name="services"/> itself, for chaining.
    /// </summary>
    public static IServiceCollection AddCodexRuns(this IServiceCollection services, CodexRunsOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        services.AddSingleton<ICodexRuns>(_ => new CodexRunsReader(options));
        return services;
    }
}
