using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary>EF Core's configuration of the pattern table: keyed on <c>PersistenceId</c>, indexed on what a statement looks a pattern up by.</summary>
internal sealed class DisplayNamePatternConfigTemplate(DisplayNameTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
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
        AppendLine("builder.HasKey(e => e.PersistenceId);");
        AppendLine("builder.Property(e => e.PersistenceId).ValueGeneratedNever();");
        AppendLine("builder.Ignore(e => e.Id);");
        // Not unique: a pattern for every category has a null category, which no database counts as a duplicate; the set action looks first.
        AppendLine("builder.HasIndex(e => new { e.TenantId, e.EntityType, e.Category, e.Language });");
        AppendLine($"builder.Property(e => e.EntityType).HasMaxLength({DisplayNamePatternColumns.MaxEntityTypeLength}).IsRequired();");
        AppendLine($"builder.Property(e => e.Category).HasMaxLength({DisplayNamePatternColumns.MaxCategoryLength});");
        AppendLine($"builder.Property(e => e.Language).HasMaxLength({DisplayNamePatternColumns.MaxLanguageLength}).IsRequired();");
        AppendLine($"builder.Property(e => e.Parts).HasMaxLength({DisplayNamePatternColumns.MaxPartsLength}).IsRequired();");
    }
}
