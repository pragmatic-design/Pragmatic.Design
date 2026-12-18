using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary>
///     <c>{Boundary}CustomFieldSource</c>: the boundary's definitions and option sets as every engine's save reads them, through the tables'
///     repositories, so each read carries the tables' filters (the caller's tenant). Its module start registers it for each of the boundary's
///     <c>[HasCustomFields]</c> entities (<c>CustomFieldSources</c>).
/// </summary>
internal sealed class CustomFieldSourceTemplate(CustomFieldBoundaryModel boundary) : CSharpTemplate
{
    private const string Runtime = "global::Pragmatic.Persistence.CustomFields";
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions";

    private CustomFieldTableModel Table => boundary.Table;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => Table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(Table.SourceTypeName, "CustomFieldSource", Table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(Table.Namespace);
        AppendLine();

        XmlSummary($"Reads <see cref=\"{Table.TypeName}\"/> and the boundary's option sets for a save that judges custom field values.");
        Class(Table.SourceTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Sealed = true },
            interfaces: [$"{Runtime}.ICustomFieldSource"]);
    }

    private void RenderBody()
    {
        AppendLine("private readonly global::System.IServiceProvider services;");
        AppendLine();
        XmlSummary("Reads through the repositories of <paramref name=\"services\"/>, the scope of the save.");
        AppendLine($"public {Table.SourceTypeName}(global::System.IServiceProvider services) => this.services = services;");
        AppendLine();
        XmlSummary("Serves each of the boundary's [HasCustomFields] entities.");
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        AppendLine("internal static void Register()");
        Block(() =>
        {
            foreach (var entity in boundary.Entities)
                AppendLine($"{Runtime}.CustomFieldSources.Register(typeof(global::{entity}), static services => new {Table.SourceTypeName}(services));");
        });
        AppendLine();

        AppendLine("/// <inheritdoc />");
        AppendLine($"public async global::System.Threading.Tasks.ValueTask<global::System.Collections.Generic.IReadOnlyList<{Runtime}.CustomFieldDefinition>> DefinitionsAsync(string entityType, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine($"var table = {Services}.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{Table.TypeName}>>(services);");
            AppendLine($"var rows = await table.FindAsync(global::Pragmatic.Specification.Spec<{Table.TypeName}>.Where(d => d.EntityType == entityType), ct).ConfigureAwait(false);");
            AppendLine($"var definitions = new global::System.Collections.Generic.List<{Runtime}.CustomFieldDefinition>(rows.Count);");
            AppendLine("foreach (var d in global::System.Linq.Enumerable.ThenBy(global::System.Linq.Enumerable.OrderBy(rows, static d => d.Order), static d => d.FieldId, global::System.StringComparer.Ordinal))");
            AppendLine("    definitions.Add(Definition(d));");
            AppendLine("return definitions;");
        });
        AppendLine();

        // One conversion for the save and the form: on an engine the row is the table's own type, not CustomFieldDefinitionBase.
        XmlSummary("The definition a stored row holds.");
        AppendLine($"internal static {Runtime}.CustomFieldDefinition Definition({Table.TypeName} d)");
        AppendLine($"    => new(d.FieldId, d.Kind, d.Label, d.Required, d.Options, d.OptionSet, d.Order, d.ReadPermission, d.WritePermission);");
        AppendLine();

        AppendLine("/// <inheritdoc />");
        if (boundary.OptionTableFullTypeName is not { } options)
        {
            Comment("The boundary has no option sets: a choice that names one finds nothing in it.");
            AppendLine("public global::System.Threading.Tasks.ValueTask<bool?> OptionAsync(string set, string key, global::System.Threading.CancellationToken ct)");
            AppendLine("    => global::System.Threading.Tasks.ValueTask.FromResult<bool?>(null);");
            return;
        }

        AppendLine("public async global::System.Threading.Tasks.ValueTask<bool?> OptionAsync(string set, string key, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine($"var table = {Services}.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<global::{options}>>(services);");
            AppendLine($"var option = await table.FirstOrDefaultAsync(global::Pragmatic.Specification.Spec<global::{options}>.Where(o => o.Set == set && o.Key == key), ct).ConfigureAwait(false);");
            AppendLine("return option?.Active;");
        });
    }
}
