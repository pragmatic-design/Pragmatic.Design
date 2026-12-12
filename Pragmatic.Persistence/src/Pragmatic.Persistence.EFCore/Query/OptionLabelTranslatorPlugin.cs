using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage;

namespace Pragmatic.Persistence.EFCore.Query;

/// <summary>Adds <see cref="OptionLabelTextTranslator" /> to the context's method translators, for the database the context is configured with.</summary>
internal sealed class OptionLabelTranslatorPlugin(
    ISqlExpressionFactory sql,
    IRelationalTypeMappingSource mappings,
    IEnumerable<IDatabaseProvider> providers,
    IDbContextOptions options) : IMethodCallTranslatorPlugin
{
    public IEnumerable<IMethodCallTranslator> Translators { get; } =
        [new OptionLabelTextTranslator(sql, mappings, providers.FirstOrDefault(p => p.IsConfigured(options))?.Name)];
}
