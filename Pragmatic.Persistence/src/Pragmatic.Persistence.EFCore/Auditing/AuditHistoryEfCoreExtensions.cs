using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pragmatic.Persistence.Auditing;

namespace Pragmatic.Persistence.EFCore.Auditing;

/// <summary>Registers the history of <c>[Audited]</c> entities over EF Core's trail.</summary>
public static class AuditHistoryEfCoreExtensions
{
    /// <summary>
    ///     Registers <see cref="IAuditHistoryReader" /> and <see cref="IAuditHistoryEraser" /> over <c>AuditDbContext</c>. The generated host calls
    ///     it with <c>AddAuditTrail()</c>; an application that registers the trail itself calls both.
    /// </summary>
    public static IServiceCollection AddAuditHistory(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<EfAuditHistory>();
        services.TryAddScoped<IAuditHistoryReader>(sp => sp.GetRequiredService<EfAuditHistory>());
        services.TryAddScoped<IAuditHistoryEraser>(sp => sp.GetRequiredService<EfAuditHistory>());
        return services;
    }
}
