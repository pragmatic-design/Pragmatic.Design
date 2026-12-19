using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Pragmatic.Persistence.UserData;

/// <summary>
///     Registers an <see cref="EnableUserDataAttribute" /> boundary's profile data: its store keyed by the boundary, and
///     <see cref="UserData{TBoundary}" />. Called by each engine's registration, which the boundary's generated registration calls.
/// </summary>
public static class UserDataServiceCollectionExtensions
{
    /// <summary>The profile data of <typeparamref name="TBoundary" />, kept by the store <paramref name="store" /> makes, once per scope.</summary>
    public static IServiceCollection AddUserData<TBoundary>(this IServiceCollection services, Func<IServiceProvider, IUserDataStore> store)
    {
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(store);
        services.TryAddKeyedScoped(typeof(TBoundary), (sp, _) => store(sp));
        services.TryAddScoped<UserData<TBoundary>>();
        return services;
    }
}
