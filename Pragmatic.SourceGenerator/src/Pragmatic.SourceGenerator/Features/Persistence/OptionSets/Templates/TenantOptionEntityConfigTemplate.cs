using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>
///     EF Core's configuration of the option table: keyed on <c>Id</c> in the <c>PersistenceId</c> column, unique on its tenant, set and key,
///     the label as JSON in one column.
/// </summary>
internal sealed class TenantOptionEntityConfigTemplate(TenantOptionTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForEntityConfig(table.TypeName, table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"EF Core configuration for <see cref=\"{table.TypeName}\"/>.");
        Class($"{table.TypeName}EntityConfig", RenderConfig,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Sealed = true },
            interfaces: [$"global::Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<{table.TypeName}>"]);
    }

    private void RenderConfig()
        => Method("Configure", RenderBody,
            accessModifier: AccessModifier.Public,
            returnType: "void",
            parameters: [new MethodParameter($"global::Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<{table.TypeName}>", "builder")]);

    private void RenderBody()
    {
        // Keyed on PersistenceId, the column the boundary's schema names for every generated table, mapped by its own name: naming a column
        // otherwise is relational configuration, and the module that declares the table need not reference EF Core's relational package.
        AppendLine("builder.HasKey(e => e.PersistenceId);");
        AppendLine("builder.Property(e => e.PersistenceId).ValueGeneratedNever();");
        AppendLine("builder.Ignore(e => e.Id);");
        AppendLine("builder.HasIndex(e => new { e.TenantId, e.Set, e.Key }).IsUnique();");
        AppendLine($"builder.Property(e => e.Set).HasMaxLength({TenantOptionMemberModel.MaxSetLength}).IsRequired();");
        AppendLine($"builder.Property(e => e.Key).HasMaxLength({TenantOptionColumns.MaxKeyLength}).IsRequired();");
        AppendLine($"builder.Property(e => e.Label){LocalizedStringType.EfConversion};");
    }
}
