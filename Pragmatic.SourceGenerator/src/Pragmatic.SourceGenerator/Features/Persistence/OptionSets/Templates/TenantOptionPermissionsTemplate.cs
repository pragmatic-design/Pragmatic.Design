using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary><c>{Boundary}OptionPermissions</c>: the two permissions the option table's operations are gated on, as a role grants them.</summary>
internal sealed class TenantOptionPermissionsTemplate(TenantOptionTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.PermissionsTypeName, "Permissions", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"Permission constants for the options of <see cref=\"{table.TypeName}\"/>.");
        Class(table.PermissionsTypeName, () =>
        {
            XmlSummary("Lists the options of a set.");
            AppendLine($"public const string Read = \"{table.ReadPermission}\";");
            XmlSummary("Adds an option to a set, and changes one's label, state or order.");
            AppendLine($"public const string Manage = \"{table.ManagePermission}\";");
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { IsStatic = true });
    }
}
