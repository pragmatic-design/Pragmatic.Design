using System.Collections.Generic;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary>
///     <c>Recompute{Boundary}DisplayNamesJob</c>: the job a pattern's change schedules. It writes every name of the boundary again, set-based in
///     key-range batches (<c>{Boundary}DisplayNames.RecomputeAsync</c>), so a pattern saved twice in a row costs two passes and loses nothing.
/// </summary>
internal sealed class DisplayNameRecomputeJobTemplate(DisplayNameTableModel table) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.JobTypeName, "Job", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated job: recomputes the display names of the {table.BoundaryName ?? table.Namespace} boundary after a pattern changes.");
        Class(table.JobTypeName, () =>
        {
            AppendLine("private readonly global::System.IServiceProvider _services;");
            AppendLine();
            AppendLine($"public {table.JobTypeName}(global::System.IServiceProvider services) => _services = services;");
            AppendLine();
            AppendLine("public async global::System.Threading.Tasks.Task ExecuteAsync(global::Pragmatic.Jobs.JobContext context, global::System.Threading.CancellationToken ct)");
            IncreaseIndent();
            AppendLine($"=> await {table.StatementsTypeName}.RecomputeAsync(_services, ct).ConfigureAwait(false);");
            DecreaseIndent();
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { Partial = true, Sealed = true },
        interfaces: new List<string> { "global::Pragmatic.Jobs.IJob" });
    }
}
