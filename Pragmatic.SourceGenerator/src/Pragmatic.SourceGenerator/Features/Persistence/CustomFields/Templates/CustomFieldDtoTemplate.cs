using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary><c>{Boundary}CustomFieldDefinitionDto</c>: a definition as the list returns it, with its projection from the table.</summary>
internal sealed class CustomFieldDtoTemplate(CustomFieldTableModel table) : TraitDtoTemplateBase
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.DtoTypeName, "Dto", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("System");
        AddUsing("System.Linq.Expressions");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated DTO for a definition of <see cref=\"{table.TypeName}\"/>.");
        Class(table.DtoTypeName, () =>
        {
            var shape = CustomFieldDtoShape.Properties();
            foreach (var property in shape)
            {
                var initializer = property.Type switch
                {
                    "string" => " = \"\";",
                    CustomFieldDtoShape.LabelType or CustomFieldDtoShape.OptionsType => " = new();",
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
