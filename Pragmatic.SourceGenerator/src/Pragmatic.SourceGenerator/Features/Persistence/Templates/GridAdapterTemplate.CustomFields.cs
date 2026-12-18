namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     A grid on a <c>[HasCustomFields]</c> entity (#1135): the DevExpress entry points take the caller's readable fields, threaded to the
///     clause and the sort, where a field named <c>customFields.&lt;id&gt;</c> is built by the runtime's <c>CustomFieldGrid</c>. The overloads
///     without them pass none, so a custom field is refused as unknown there, as on PrimeNG's entry point.
/// </summary>
internal sealed partial class GridAdapterTemplate
{
    private const string Columns = "global::Pragmatic.Persistence.CustomFields.CustomFieldColumns";

    /// <summary>The extra parameter of a method that reaches a clause or a sort; empty for an entity without custom fields.</summary>
    private string FieldsParameter => _model.HasCustomFields ? $", {Columns} customFields" : "";

    /// <summary>The extra argument passing the fields on.</summary>
    private string FieldsArgument => _model.HasCustomFields ? ", customFields" : "";

    /// <summary>The extra argument of an entry point that takes no fields: none.</summary>
    private string NoFields => _model.HasCustomFields ? $", {Columns}.None" : "";

    private string CustomFieldGrid => $"{Adapters}.CustomFieldGrid<{_model.EntityTypeFullName}>";

    /// <summary>The runtime builder of the custom fields' clauses and sorts, on the entity's values column.</summary>
    private void RenderCustomFieldGrid()
    {
        if (!_model.HasCustomFields)
            return;
        AppendLine($"private static readonly {CustomFieldGrid} s_customFields = new(\"{Core.TraitPropertyResolver.CustomFieldsMember}\", e => e.{Core.TraitPropertyResolver.CustomFieldsMember});");
        AppendLine();
    }

    /// <summary><c>Apply(query, options)</c> with no custom field, for an entity that has them.</summary>
    private void RenderDevExpressApplyWithoutFields()
    {
        if (!_model.HasCustomFields)
            return;
        XmlSummary("Applies DevExpress LoadOptions to the query, with no custom field: a field named customFields.<id> is refused.");
        AppendLine($"public static IQueryable<{_model.EntityTypeFullName}> Apply(IQueryable<{_model.EntityTypeFullName}> query, DevExpressLoadOptions options)");
        IncreaseIndent();
        AppendLine($"=> Apply(query, options, {Columns}.None);");
        DecreaseIndent();
        AppendLine();
    }

    /// <summary><c>LoadAsync(repository, options, ct)</c> with no custom field, for an entity that has them.</summary>
    private void RenderDevExpressLoadWithoutFields()
    {
        if (!_model.HasCustomFields)
            return;
        var entity = _model.EntityTypeFullName;
        XmlSummary("The page a DevExpress grid asked for, with no custom field: a field named customFields.<id> is refused.");
        AppendLine($"public static global::System.Threading.Tasks.Task<global::Pragmatic.Persistence.Query.Results.PagedResult<{entity}>> LoadAsync(global::Pragmatic.Persistence.Repository.IReadRepository<{entity}> repository, DevExpressLoadOptions options, global::System.Threading.CancellationToken ct = default)");
        IncreaseIndent();
        AppendLine($"=> LoadAsync(repository, options, {Columns}.None, ct);");
        DecreaseIndent();
        AppendLine();
    }
}
