namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class QueryInvokerTemplate
{
    /// <summary>
    ///     After the read, the caller's part of each result's custom field values (#1135): a value whose field the caller may not read is absent,
    ///     on every engine, whatever the read came from — the database or the query's cache.
    /// </summary>
    /// <remarks>
    ///     On the cache: the filter runs after it, on every call, so the entry holds every value and is shared by every caller. It is set on the
    ///     instance the cache hands out, which <c>HybridCache</c> deserializes for each read: one caller's part never reaches the next.
    /// </remarks>
    /// <param name="items">The expression of the results, an <c>IEnumerable</c> of the result type.</param>
    private void RenderCustomFieldReads(string items)
    {
        if (!_model.FiltersCustomFields)
            return;

        var result = $"global::{_model.ResultTypeFullName}";
        AppendLine($"await global::Pragmatic.Persistence.CustomFields.CustomFieldSources.KeepReadableAsync<{result}>(");
        IncreaseIndent();
        AppendLine($"typeof(global::{_model.EntityTypeFullName}), {items},");
        AppendLine("static r => r.CustomFields, static (r, values) => r.CustomFields = values, _services,");
        AppendLine("global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<global::Pragmatic.Identity.ICurrentUser>(_services),");
        AppendLine("cancellationToken).ConfigureAwait(false);");
        DecreaseIndent();
    }
}
