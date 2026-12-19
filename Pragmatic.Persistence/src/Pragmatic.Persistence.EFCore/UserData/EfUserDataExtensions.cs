using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Persistence.UserData;

namespace Pragmatic.Persistence.EFCore.UserData;

/// <summary>
///     The profile data of an <see cref="EnableUserDataAttribute" /> boundary EF Core persists. Called by the boundary's generated registration;
///     its generated context maps the table (<see cref="UserDataRecordConfiguration" />).
/// </summary>
public static class EfUserDataExtensions
{
    /// <summary>The profile data of <typeparamref name="TBoundary" />, over its context.</summary>
    public static IServiceCollection AddEfUserData<TBoundary>(this IServiceCollection services)
        => services.AddUserData<TBoundary>(sp => new EfUserDataStore(sp.GetRequiredKeyedService<DbContext>(typeof(TBoundary))));
}
