using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary>The pattern table EF Core maps: <c>{Boundary}DisplayNamePattern : DisplayNamePatternBase</c>, its members all the base class's.</summary>
internal sealed class DisplayNamePatternEntityTemplate(DisplayNameTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.TypeName, "Entity", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated display name patterns of the {table.BoundaryName ?? table.Namespace} boundary: how its tenants name its records.");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(table.TypeName, static () => { },
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true },
            baseType: "global::Pragmatic.Persistence.DisplayNames.DisplayNamePatternBase");
    }
}
