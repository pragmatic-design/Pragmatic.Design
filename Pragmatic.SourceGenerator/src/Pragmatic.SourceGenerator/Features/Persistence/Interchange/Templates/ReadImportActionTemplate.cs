using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     Generates <c>Read{Entity}ImportAction</c> (#1142): <c>GET /api/{boundary}/{entities}/imports/{id}</c>, where an import that runs as a job
///     is followed. The run is the job's progress; a job of another type or of another tenant is not found.
/// </summary>
internal sealed class ReadImportActionTemplate(EntityMetadataModel entity, bool tenanted) : CSharpTemplate
{
    private const string Interchange = "global::Pragmatic.Persistence.Interchange";
    private const string RunType = Interchange + ".ImportRun";
    private const string ResultType = $"global::Pragmatic.Result.Result<{RunType}, global::Pragmatic.Result.IError>";

    private string TypeName => InterchangeNames.ReadImportAction(entity);

    /// <summary>The job's type as the scheduler records it: its full name.</summary>
    private string JobType => string.IsNullOrEmpty(entity.Namespace) ? InterchangeNames.ImportJob(entity) : $"{entity.Namespace}.{InterchangeNames.ImportJob(entity)}";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[Importable(JobAboveRows = …)] on {entity.TypeName}";

    public override Artifact RenderOutput() => new(VirtualFolderHints.ForType(TypeName, "Action", entity.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(entity.Namespace);
        AppendLine();
        XmlSummary($"SG-generated read of an import of <see cref=\"global::{entity.FullTypeName}\"/> records that runs as a job.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{entity.BoundaryTypeFullName}>]");
        Class(TypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"global::Pragmatic.Actions.Abstractions.DomainAction<{RunType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        if (tenanted)
            AppendLine("private global::Pragmatic.MultiTenancy.ITenantContext? _tenant;");
        AppendLine();
        XmlSummary("The run: the id the import answered with.");
        AppendLine("public global::System.Guid Id { get; init; }");
        AppendLine();
        AppendLine($"public override async global::System.Threading.Tasks.Task<{ResultType}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine("var job = await global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Jobs.IJobStore>(_services)");
            AppendLine("    .GetAsync(Id, ct).ConfigureAwait(false);");
            AppendLine("// Another tenant's import, or a job of another kind, is not this route's to show: it is not found, as an id nobody issued.");
            var otherTenant = tenanted ? " || (_tenant?.TenantId is { } tenant && job.TenantId != tenant)" : "";
            AppendLine($"if (job is null || job.JobType != \"{JobType}\"{otherTenant})");
            AppendLine($"    return {ResultType}.Failure(global::Pragmatic.Result.Http.NotFoundError.For(\"ImportRun\", Id));");
            AppendLine($"return {ResultType}.Success({Interchange}.ImportRuns.Read(job.Id, job.Progress, job.Status.ToString(), job.Error));");
        });
    }
}
