using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary><c>{Boundary}OptionDto</c>: an option as the list of its set returns it, with its projection from the table.</summary>
internal sealed class TenantOptionDtoTemplate(TenantOptionTableModel table) : TraitDtoTemplateBase
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.DtoTypeName, "Dto", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("System");
        AddUsing("System.Linq.Expressions");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated DTO for an option of <see cref=\"{table.TypeName}\"/>.");
        Class(table.DtoTypeName, () =>
        {
            var shape = TenantOptionDtoShape.Properties();
            foreach (var property in shape)
            {
                var initializer = property.Type switch
                {
                    "string" => " = \"\";",
                    TenantOptionDtoShape.LabelType => " = new();",
                    _ => "",
                };
                AppendLine($"public {property.Type} {property.Name} {{ get; init; }}{initializer}");
            }

            AppendLine();
            RenderProjection(shape, table.TypeName, table.DtoTypeName, expressionBodied: false);
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { Sealed = true });
    }
}
