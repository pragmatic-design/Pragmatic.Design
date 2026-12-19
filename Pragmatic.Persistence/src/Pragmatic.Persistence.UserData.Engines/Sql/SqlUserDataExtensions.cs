using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.Sql;

namespace Pragmatic.Persistence.UserData.Engines.Sql;

/// <summary>
///     The profile data of an <c>[EnableUserData]</c> boundary the Sql engine serves. Called by the boundary's generated
///     <c>Add{Boundary}Persistence</c>; the table is in the database's schema, with the boundary's.
/// </summary>
public static class SqlUserDataExtensions
{
    /// <summary>The profile data of <typeparamref name="TBoundary" />, over its session.</summary>
    public static IServiceCollection AddSqlUserData<TBoundary>(this IServiceCollection services)
        => services.AddUserData<TBoundary>(sp => new SqlUserDataStore(sp.GetRequiredKeyedService<SqlSession>(typeof(TBoundary))));
}
