using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary><c>{Boundary}CustomFieldPermissions</c>: the two permissions the definitions' operations are gated on, as a role grants them.</summary>
internal sealed class CustomFieldPermissionsTemplate(CustomFieldTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.PermissionsTypeName, "Permissions", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"Permission constants for the custom field definitions of <see cref=\"{table.TypeName}\"/>.");
        Class(table.PermissionsTypeName, () =>
        {
            XmlSummary("Lists an entity type's definitions, and reads its form.");
            AppendLine($"public const string Read = \"{table.ReadPermission}\";");
            XmlSummary("Defines a field, and changes a definition.");
            AppendLine($"public const string Manage = \"{table.ManagePermission}\";");
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { IsStatic = true });
    }
}
