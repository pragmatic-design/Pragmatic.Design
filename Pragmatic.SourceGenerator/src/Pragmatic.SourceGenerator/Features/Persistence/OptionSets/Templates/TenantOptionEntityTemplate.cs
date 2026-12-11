using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>The option table EF Core maps: <c>{Boundary}Option : TenantOptionBase</c>, its members all the base class's.</summary>
internal sealed class TenantOptionEntityTemplate(TenantOptionTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.TypeName, "Entity", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated option table of the {table.BoundaryName ?? table.Namespace} boundary: the options its tenants write for the sets its entities name.");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(table.TypeName, static () => { },
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true },
            baseType: "global::Pragmatic.Persistence.OptionSets.TenantOptionBase");
    }
}
