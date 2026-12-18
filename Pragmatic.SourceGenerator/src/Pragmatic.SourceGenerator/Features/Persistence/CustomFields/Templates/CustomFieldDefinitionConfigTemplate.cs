using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary>
///     EF Core's configuration of the definitions table: keyed on <c>PersistenceId</c>, unique on its tenant, entity type and field id, the label and
///     the options as JSON in one column each. The kind is its name, as EF Core stores a trait table's enum.
/// </summary>
internal sealed class CustomFieldDefinitionConfigTemplate(CustomFieldTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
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
        // As the option table: keyed on PersistenceId by its own name, so the module need not reference EF Core's relational package.
        AppendLine("builder.HasKey(e => e.PersistenceId);");
        AppendLine("builder.Property(e => e.PersistenceId).ValueGeneratedNever();");
        AppendLine("builder.Ignore(e => e.Id);");
        AppendLine("builder.HasIndex(e => new { e.TenantId, e.EntityType, e.FieldId }).IsUnique();");
        AppendLine($"builder.Property(e => e.EntityType).HasMaxLength({CustomFieldColumns.MaxEntityTypeLength}).IsRequired();");
        AppendLine($"builder.Property(e => e.FieldId).HasMaxLength({CustomFieldColumns.MaxFieldIdLength}).IsRequired();");
        // By name, as every trait table stores an enum on EF Core: the host's schema reads a trait entity's enum as varchar(32).
        AppendLine("builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(32);");
        AppendLine($"builder.Property(e => e.Label){LocalizedStringType.EfConversion};");
        AppendLine("builder.Property(e => e.Options).HasConversion(new global::Pragmatic.Persistence.EFCore.Converters.CustomFieldOptionsConverter()).IsRequired();");
        AppendLine($"builder.Property(e => e.OptionSet).HasMaxLength({CustomFieldColumns.MaxOptionSetLength});");
        AppendLine($"builder.Property(e => e.ReadPermission).HasMaxLength({CustomFieldColumns.MaxPermissionLength});");
        AppendLine($"builder.Property(e => e.WritePermission).HasMaxLength({CustomFieldColumns.MaxPermissionLength});");
    }
}
