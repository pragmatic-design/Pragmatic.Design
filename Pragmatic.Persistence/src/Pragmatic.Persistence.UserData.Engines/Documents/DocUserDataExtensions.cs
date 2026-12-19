using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Documents;

namespace Pragmatic.Persistence.UserData.Engines.Documents;

/// <summary>
///     The profile data of an <c>[EnableUserData]</c> boundary the documents engine serves. Called by the boundary's generated
///     <c>Add{Boundary}Persistence</c>; the collection is in the boundary's <c>{Boundary}DocSchema</c>.
/// </summary>
public static class DocUserDataExtensions
{
    /// <summary>The profile data of <typeparamref name="TBoundary" />, over its session.</summary>
    public static IServiceCollection AddDocUserData<TBoundary>(this IServiceCollection services)
        => services.AddUserData<TBoundary>(sp => new DocUserDataStore(sp.GetRequiredKeyedService<DocSession>(typeof(TBoundary))));
}
