using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary>
///     <c>Get{Boundary}CustomFieldFormAction</c>: the fields of an entity type a form shows the caller, through the table's filters (the
///     caller's tenant), each saying whether the caller may write it (<c>CustomFieldForms</c>).
/// </summary>
internal sealed class CustomFieldFormActionTemplate(CustomFieldTableModel table) : CSharpTemplate
{
    private const string Fields = "global::System.Collections.Generic.IReadOnlyList<global::Pragmatic.Persistence.CustomFields.CustomFieldFormField>";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.FormActionTypeName, "Action", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("Pragmatic.Actions.Abstractions");
        AddUsing("Pragmatic.Actions.Attributes");
        AddUsing("Pragmatic.Result");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated action: the custom fields of an entity type a form shows the caller, from <see cref=\"{table.TypeName}\"/>.");
        AppendLine("[DomainAction]");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(table.FormActionTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"DomainAction<{Fields}>");
    }

    private void RenderBody()
    {
        AppendLine($"private global::Pragmatic.Persistence.Repository.IRepository<{table.TypeName}> _definitions = null!;");
        AppendLine("private global::Pragmatic.Identity.ICurrentUser? _currentUser;");
        AppendLine();
        AppendLine("public required string EntityType { get; init; }");
        AppendLine();
        AppendLine($"public override async global::System.Threading.Tasks.Task<Result<{Fields}, IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine("var entityType = EntityType;");
            AppendLine($"var rows = await _definitions.FindAsync(global::Pragmatic.Specification.Spec<{table.TypeName}>.Where(d => d.EntityType == entityType), ct).ConfigureAwait(false);");
            AppendLine($"var definitions = global::System.Linq.Enumerable.Select(rows, {table.SourceTypeName}.Definition);");
            AppendLine($"return Result<{Fields}, IError>.Success(global::Pragmatic.Persistence.CustomFields.CustomFieldForms.For(definitions, _currentUser));");
        });
    }
}
