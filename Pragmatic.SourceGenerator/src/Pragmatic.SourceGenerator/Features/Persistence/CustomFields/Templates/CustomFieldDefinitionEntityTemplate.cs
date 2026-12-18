using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary>The definitions table EF Core maps: <c>{Boundary}CustomFieldDefinition : CustomFieldDefinitionBase</c>, its members all the base class's.</summary>
internal sealed class CustomFieldDefinitionEntityTemplate(CustomFieldTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.TypeName, "Entity", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated custom field definitions of the {table.BoundaryName ?? table.Namespace} boundary: the fields its tenants add to its entities.");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(table.TypeName, static () => { },
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true },
            baseType: "global::Pragmatic.Persistence.CustomFields.CustomFieldDefinitionBase");
    }
}
