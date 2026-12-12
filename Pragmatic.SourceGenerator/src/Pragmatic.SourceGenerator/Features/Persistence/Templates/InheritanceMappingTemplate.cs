using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     Generates OnModelCreating inheritance mapping configuration
///     (TPH discriminator, TPT table mapping, TPC concrete tables).
/// </summary>
internal sealed class InheritanceMappingTemplate : CSharpTemplate
{
    private readonly InheritanceMappingModel _model;

    public InheritanceMappingTemplate(InheritanceMappingModel model) => _model = model;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? SourceInfo => $"{_model.BaseTypeName} Inheritance ({_model.Strategy}) from {_model.Namespace}";
    protected override string? TriggerInfo => $"[Inheritance] on {_model.BaseTypeName}";

    public override Artifact RenderOutput() => new(
        VirtualFolderHints.ForType(_model.BaseTypeName, "InheritanceMapping", _model.Namespace),
        ToSourceText());

    protected override bool Validate() => _model is { IsValid: true, HasDerivedTypes: true };

    public override void RenderFile()
    {
        AddUsing("Microsoft.EntityFrameworkCore");

        AppendNamespace(_model.Namespace);
        AppendLine();

        var className = NamingHelper.AppendSuffix(_model.BaseTypeName, "InheritanceConfiguration");

        XmlSummary(
            $"Generated inheritance mapping ({_model.Strategy}) for <see cref=\"{_model.BaseTypeName}\"/> hierarchy.");

        // Public because BoundaryDbContext (generated in the Host project) calls Configure()
        Class(className, RenderBody,
            modifiers: new ClassModifiers { IsStatic = true });
    }

    private void RenderBody()
    {
        XmlSummary($"Configures inheritance mapping for the {_model.BaseTypeName} hierarchy.");

        Method("Configure", () =>
        {
            switch (_model.Strategy.ToUpperInvariant())
            {
                case "TPH":
                    RenderTphConfiguration();
                    break;
                case "TPT":
                    RenderTptConfiguration();
                    break;
                case "TPC":
                    RenderTpcConfiguration();
                    break;
            }
        },
        "void",
        new List<MethodParameter>
        {
            new("global::Microsoft.EntityFrameworkCore.ModelBuilder", "modelBuilder")
        },
        modifiers: new MethodModifiers { IsStatic = true });
    }

    private void RenderTphConfiguration()
    {
        AppendLine($"modelBuilder.Entity<{_model.BaseFullTypeName}>()");
        AppendLine($"    .HasDiscriminator<string>(\"{_model.DiscriminatorColumn}\")");

        foreach (var derived in _model.DerivedTypes)
        {
            var discriminator = derived.DiscriminatorValue ?? derived.TypeName;
            AppendLine($"    .HasValue<{derived.FullTypeName}>(\"{discriminator}\")");
        }

        AppendLine("    ;");
    }

    /// <remarks>
    ///     The table name is <see cref="DerivedTypeModel.TableName" />, which <c>EntityTableName</c> computes
    ///     with the same rule as for a standalone entity and as the migration schema. A rule of its own
    ///     here disagreed twice: a bare <c>+ "s"</c> put a derived <c>Category</c> in <c>Categorys</c>,
    ///     and ignoring <c>[Table]</c> left EF Core querying a table the migrator never created.
    /// </remarks>
    private void RenderTptConfiguration()
    {
        foreach (var derived in _model.DerivedTypes)
            RenderTable(derived);
    }

    private void RenderTpcConfiguration()
    {
        AppendLine($"modelBuilder.Entity<{_model.BaseFullTypeName}>().UseTpcMappingStrategy();");
        foreach (var derived in _model.DerivedTypes)
            RenderTable(derived);
    }

    private void RenderTable(DerivedTypeModel derived)
        => AppendLine(derived.TableSchema is { } schema
            ? $"modelBuilder.Entity<{derived.FullTypeName}>().ToTable(\"{derived.TableName}\", \"{schema}\");"
            : $"modelBuilder.Entity<{derived.FullTypeName}>().ToTable(\"{derived.TableName}\");");
}
