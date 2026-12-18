using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary><c>{Boundary}DisplayNamePatternDto</c>: a pattern as the list returns it, its parts as stored, with its projection from the table.</summary>
internal sealed class DisplayNamePatternDtoTemplate(DisplayNameTableModel table) : TraitDtoTemplateBase
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.DtoTypeName, "Dto", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("System");
        AddUsing("System.Linq.Expressions");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated DTO for a pattern of <see cref=\"{table.TypeName}\"/>.");
        Class(table.DtoTypeName, () =>
        {
            var shape = DisplayNamePatternDtoShape.Properties();
            foreach (var property in shape)
                AppendLine($"public {property.Type} {property.Name} {{ get; init; }}{(property.Type == "string" ? " = \"\";" : "")}");

            AppendLine();
            RenderProjection(shape, table.TypeName, table.DtoTypeName, expressionBodied: false);
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { Sealed = true });
    }
}
