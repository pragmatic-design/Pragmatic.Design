using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Pragmatic.Persistence.Connections;

/// <summary>Registers <see cref="ReadYourWrites" />: called wherever a read connection is registered, on any engine.</summary>
public static class ReadYourWritesServiceCollectionExtensions
{
    /// <summary>
    ///     Keeps a caller's reads on the primary for <see cref="ReadYourWritesOptions.Window" /> after each of their writes. Idempotent; the
    ///     options are the ones registered, or the defaults (five seconds).
    /// </summary>
    public static IServiceCollection AddReadYourWrites(this IServiceCollection services)
    {
        Ensure.Ensure.ThrowIfNull(services);
        services.TryAddSingleton(new ReadYourWritesOptions());
        services.TryAddSingleton(sp => new ReadYourWrites(
            sp.GetRequiredService<ReadYourWritesOptions>(), sp.GetService<global::Pragmatic.Caching.ICacheStack>(), sp.GetService<TimeProvider>()));
        return services;
    }
}
