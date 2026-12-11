using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>
///     <c>{Boundary}OptionCheck</c>: looks a key a write chose up in the option table, through its repository, so the read carries the table's
///     filters (the caller's tenant) on every engine. A generated mutation records a call to it where a <c>[TenantOptions]</c> member changes.
/// </summary>
internal sealed class TenantOptionCheckTemplate(TenantOptionTableModel table) : CSharpTemplate
{
    private const string ValidationError = "global::Pragmatic.Validation.Types.ValidationError";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.CheckTypeName, "OptionCheck", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"Looks a key up in <see cref=\"{table.TypeName}\"/>, the caller's tenant's options.");
        Class(table.CheckTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { IsStatic = true });
    }

    private void RenderBody()
    {
        XmlSummary("Null when the set holds the key and the option is active; the refusal for the member otherwise.");
        AppendLine($"public static async global::System.Threading.Tasks.Task<{ValidationError}?> CheckAsync(global::System.IServiceProvider services, "
                   + "string member, string set, string key, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine($"var options = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{table.TypeName}>>(services);");
            AppendLine($"var option = await options.FirstOrDefaultAsync(global::Pragmatic.Specification.Spec<{table.TypeName}>.Where(o => o.Set == set && o.Key == key), ct).ConfigureAwait(false);");
            AppendLine("if (option is null)");
            IncreaseIndent();
            AppendLine($"return {ValidationError}.Valid.WithFor(member, \"validation.option.unknown\", (\"key\", key));");
            DecreaseIndent();
            AppendLine($"return option.Active ? null : {ValidationError}.Valid.WithFor(member, \"validation.option.inactive\", (\"key\", key));");
        });
    }
}
