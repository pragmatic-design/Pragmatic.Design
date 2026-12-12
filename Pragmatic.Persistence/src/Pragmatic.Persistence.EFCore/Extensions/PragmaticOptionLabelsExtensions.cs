using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Pragmatic.Persistence.EFCore.Interceptors;
using Pragmatic.Persistence.EFCore.Query;

namespace Pragmatic.Persistence.EFCore.Extensions;

/// <summary>What a context needs to read, sort and filter by the label of an option kept in a table (#1134).</summary>
public static class PragmaticOptionLabelsExtensions
{
    /// <summary>
    ///     Lets the context's queries read an option's label: the option table a generated query names (<c>OptionLabels.Table</c>) becomes the
    ///     context's own, and one language of a label (<c>OptionLabels.Text</c>) becomes the database's JSON extraction. Every context the
    ///     generator registers calls it; a context built by hand calls it to run the same queries.
    /// </summary>
    public static DbContextOptionsBuilder UseOptionLabels(this DbContextOptionsBuilder options)
    {
        Ensure.Ensure.ThrowIfNull(options);
        options.AddInterceptors(OptionTableQueryInterceptor.Instance);
        ((IDbContextOptionsBuilderInfrastructure)options).AddOrUpdateExtension(new OptionLabelsOptionsExtension());
        return options;
    }
}
