using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     Generates <c>Import{Entity}Job</c> (#1142): an import above <c>JobAboveRows</c> rows, run in the background. The import action keeps the
///     file in <c>IFileStorage</c> and schedules the job with its address; the job reads the rows through the action's own code, reports its run
///     as its progress every batch and once it ends, and deletes the file.
/// </summary>
/// <remarks>
///     The rows run as internal calls: the job has no caller, and the import that scheduled it required the import permission. Each row is
///     still judged by its mutation's rules, and audited as the job's.
/// </remarks>
internal sealed class ImportJobTemplate(EntityMetadataModel entity) : CSharpTemplate
{
    private const string Interchange = "global::Pragmatic.Persistence.Interchange";
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions";

    /// <summary>The storage container the files of the imports waiting to run are kept in.</summary>
    public const string Container = "imports";

    private string TypeName => InterchangeNames.ImportJob(entity);
    private string Action => InterchangeNames.Qualified(entity, InterchangeNames.ImportAction(entity));

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[Importable(JobAboveRows = …)] on {entity.TypeName}";

    public override Artifact RenderOutput() => new(VirtualFolderHints.ForType(TypeName, "Job", entity.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(entity.Namespace);
        AppendLine();
        XmlSummary($"SG-generated job: an import of <see cref=\"global::{entity.FullTypeName}\"/> records too large to run in the request.");
        Class(TypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            interfaces: new List<string> { "global::Pragmatic.Jobs.IJob<string>" });
    }

    private void RenderBody()
    {
        AppendLine("private readonly global::System.IServiceProvider _services;");
        AppendLine();
        AppendLine($"public {TypeName}(global::System.IServiceProvider services) => _services = services;");
        AppendLine();
        XmlSummary("Keeps the file and schedules the job; the run's id is the job's.");
        AppendLine($"internal static async global::System.Threading.Tasks.Task<{Interchange}.ImportRun> ScheduleAsync(global::System.IServiceProvider services, global::System.IO.Stream file, string fileName, int total, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine($"var stored = await {Services}.GetRequiredService<global::Pragmatic.Storage.IFileStorage>(services).SaveAsync(file, fileName, \"{Container}\", ct).ConfigureAwait(false);");
            AppendLine($"var id = await {Services}.GetRequiredService<global::Pragmatic.Jobs.IJobScheduler>(services)");
            AppendLine($"    .ScheduleAsync<{TypeName}, string>(stored.ToString(), ct: ct).ConfigureAwait(false);");
            AppendLine($"return new {Interchange}.ImportRun(id, {Interchange}.ImportRunState.Queued, total, 0, null);");
        });
        AppendLine();
        AppendLine("public async global::System.Threading.Tasks.Task ExecuteAsync(string file, global::Pragmatic.Jobs.JobContext context, global::System.Threading.CancellationToken ct)");
        Block(RenderExecute);
    }

    private void RenderExecute()
    {
        AppendLine($"var store = {Services}.GetRequiredService<global::Pragmatic.Jobs.IJobStore>(_services);");
        AppendLine($"var storage = {Services}.GetRequiredService<global::Pragmatic.Storage.IFileStorage>(_services);");
        AppendLine("var uri = new global::System.Uri(file, global::System.UriKind.RelativeOrAbsolute);");
        AppendLine($"{Interchange}.ImportTable? table = null;");
        AppendLine("var stream = await storage.GetAsync(uri, ct).ConfigureAwait(false);");
        AppendLine("if (stream is not null)");
        Block(() =>
        {
            AppendLine("await using (stream.ConfigureAwait(false))");
            Block(() =>
            {
                AppendLine("using var buffer = new global::System.IO.MemoryStream();");
                AppendLine("await stream.CopyToAsync(buffer, ct).ConfigureAwait(false);");
                AppendLine("buffer.Position = 0;");
                AppendLine($"table = {Action}.Read({Interchange}.InterchangeFormats.OfFile(file), buffer);");
            });
        });
        AppendLine();
        AppendLine("if (table is null)");
        Block(() =>
        {
            AppendLine($"await store.ReportProgressAsync(context.JobId, {Interchange}.ImportRuns.Write(new {Interchange}.ImportRun(context.JobId, {Interchange}.ImportRunState.Failed, 0, 0, null,");
            AppendLine("    \"The file kept for the import is gone, or can no longer be read.\")), ct).ConfigureAwait(false);");
            AppendLine("return;");
        });
        AppendLine();
        AppendLine("var total = table.Rows.Count;");
        AppendLine($"var report = await {Action}.RunAsync(table, false, _services,");
        AppendLine($"    {Services}.GetService<global::Pragmatic.Internationalization.Providers.IStringLocalizer>(_services),");
        AppendLine($"    (processed, token) => store.ReportProgressAsync(context.JobId, {Interchange}.ImportRuns.Write(new {Interchange}.ImportRun(context.JobId, {Interchange}.ImportRunState.Running, total, processed, null)), token),");
        AppendLine("    internalCalls: true, ct).ConfigureAwait(false);");
        AppendLine($"await store.ReportProgressAsync(context.JobId, {Interchange}.ImportRuns.Write(new {Interchange}.ImportRun(context.JobId, {Interchange}.ImportRunState.Completed, total, total, report)), ct).ConfigureAwait(false);");
        AppendLine("await storage.DeleteAsync(uri, ct).ConfigureAwait(false);");
    }
}
