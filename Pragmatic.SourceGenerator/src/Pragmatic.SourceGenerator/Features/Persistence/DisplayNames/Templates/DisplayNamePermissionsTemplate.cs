using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary><c>{Boundary}DisplayNamePermissions</c>: the two permissions the patterns' operations are gated on, as a role grants them.</summary>
internal sealed class DisplayNamePermissionsTemplate(DisplayNameTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.PermissionsTypeName, "Permissions", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"Permission constants for the display name patterns of <see cref=\"{table.TypeName}\"/>.");
        Class(table.PermissionsTypeName, () =>
        {
            XmlSummary("Lists an entity type's patterns.");
            AppendLine($"public const string Read = \"{table.ReadPermission}\";");
            XmlSummary("Writes a pattern, which recomputes the names it applies to.");
            AppendLine($"public const string Manage = \"{table.ManagePermission}\";");
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { IsStatic = true });
    }
}
