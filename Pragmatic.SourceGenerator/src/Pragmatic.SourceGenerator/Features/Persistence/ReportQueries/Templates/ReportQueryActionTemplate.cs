using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Templates;

/// <summary>
///     Generates one operation of an <c>[EnableReportQueries]</c> boundary (<c>RunBillingReportQueryAction</c>, …): its inputs, and a call into
///     <c>ReportQueries&lt;TBoundary&gt;</c>, which checks the definitions and keeps each tenant to its queries.
/// </summary>
internal sealed class ReportQueryActionTemplate(ReportQueriesBoundaryModel model, ReportQueryOperation operation) : CSharpTemplate
{
    private const string Error = "global::Pragmatic.Result.IError";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/ReportQueries";
    protected override string? TriggerInfo => $"[EnableReportQueries] on {model.BoundaryFullTypeName}";

    private string TypeName => model.ActionTypeName(operation);

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(TypeName, "Action", model.Namespace), ToSourceText());

    protected override bool Validate() => model.IsOnBoundary;

    public override void RenderFile()
    {
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary($"SG-generated {operation} of the report queries of <see cref=\"global::{model.BoundaryFullTypeName}\"/>.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{model.BoundaryFullTypeName}>]");
        var returnType = ReportQueriesOperationModels.ReturnType(operation);
        Class(TypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: returnType is null
                ? "global::Pragmatic.Actions.Abstractions.VoidDomainAction"
                : $"global::Pragmatic.Actions.Abstractions.DomainAction<{returnType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine();
        foreach (var input in ReportQueriesOperationModels.Inputs(operation))
            AppendLine(input.IsRequired
                ? $"public required {input.TypeName} {input.Name} {{ get; init; }}"
                : $"public {input.TypeName} {input.Name} {{ get; init; }}");
        AppendLine();

        var returnType = ReportQueriesOperationModels.ReturnType(operation);
        var result = returnType is null ? $"global::Pragmatic.Result.VoidResult<{Error}>" : $"global::Pragmatic.Result.Result<{returnType}, {Error}>";
        AppendLine($"public override async global::System.Threading.Tasks.Task<{result}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"var reports = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{model.Service}>(_services);");
            AppendLine($"return await reports.{Call()}.ConfigureAwait(false);");
        });
    }

    private string Call() => operation switch
    {
        ReportQueryOperation.List => "ListAsync(ct)",
        ReportQueryOperation.Get => "GetAsync(Id, ct)",
        ReportQueryOperation.Save => "SaveAsync(Name, Definition, ct)",
        ReportQueryOperation.Update => "UpdateAsync(Id, Name, Definition, ct)",
        ReportQueryOperation.Publish => "PublishAsync(Id, ct)",
        ReportQueryOperation.Run => "RunAsync(Id, ct)",
        _ => "DeleteAsync(Id, ct)",
    };
}
