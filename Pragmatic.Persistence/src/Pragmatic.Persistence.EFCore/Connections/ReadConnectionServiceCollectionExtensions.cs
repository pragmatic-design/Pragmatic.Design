using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pragmatic.Persistence.Connections;

namespace Pragmatic.Persistence.EFCore.Connections;

/// <summary>Registers a database's read connection for the EF Core contexts: called by the generated host for each database that declares one.</summary>
public static class ReadConnectionServiceCollectionExtensions
{
    /// <summary>
    ///     Sends the reads of the contexts on the database configured at <paramref name="primaryKey" /> to the connection configured at
    ///     <paramref name="readKey" />. Both are read from the host's final configuration when the first context opens; a read key with no value,
    ///     or with the primary's, leaves the database reading its primary.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="primaryKey">The configuration key the contexts are configured from (<c>ConnectionStrings:App</c>).</param>
    /// <param name="readKey">The configuration key of the read connection (<c>ConnectionStrings:App:Read</c>): a replica, or the primary under a read-only account.</param>
    public static IServiceCollection AddReadConnection(this IServiceCollection services, string primaryKey, string readKey)
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(primaryKey);
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(readKey);

        KeysOf(services).Add(primaryKey, readKey);
        services.TryAddSingleton(sp => new ReadConnections(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ReadConnectionKeys>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IInterceptor, ReadConnectionInterceptor>());
        return services.AddReadYourWrites();
    }

    // One list per host, whichever database is registered first: an instance, so the next call finds it and adds to it.
    private static ReadConnectionKeys KeysOf(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(ReadConnectionKeys) && descriptor.ImplementationInstance is ReadConnectionKeys existing)
                return existing;
        }

        var keys = new ReadConnectionKeys();
        services.AddSingleton(keys);
        return keys;
    }
}
