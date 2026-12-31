using System;
using Microsoft.Extensions.DependencyInjection;

namespace Feature.Subagents;

/// <summary>Registration of the module in a service collection.</summary>
public static class SubagentsServices
{
    /// <summary>
    /// Registers <paramref name="options"/> as a singleton and <see cref="SubagentsForm"/> as
    /// transient (one window per resolve). Throws <see cref="ArgumentNullException"/> for a null
    /// argument. Returns <paramref name="services"/> itself, for chaining.
    /// </summary>
    public static IServiceCollection AddSubagents(this IServiceCollection services, SubagentsOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        services.AddSingleton(options);
        services.AddTransient<SubagentsForm>();
        return services;
    }
}
