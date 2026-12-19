using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     Generates <c>Import{Entity}Action</c> (#1142): a JSON, CSV or XLSX file uploaded to <c>POST /api/{boundary}/{entities}/import?dryRun=</c>,
///     each row written through the entity's create mutation, or its update one when the declared key finds the record, so the row is judged,
///     permitted and audited as a write through the API is.
/// </summary>
/// <remarks>
///     <para>
///         The columns are the mutations' members camel-cased, as a grid names them, so a file the export wrote reads back. Each cell is read as
///         its member's type by code written for that member; a header no member has is reported, a cell that is not its member's type refuses
///         its row. A dry run judges every row and saves none.
///     </para>
///     <para>
///         Above <c>JobAboveRows</c> rows, and with Jobs and Storage referenced, the file is kept in storage and the rows run as a job; the run
///         reads back from <c>GET …/imports/{runId}</c>.
///     </para>
/// </remarks>
internal sealed partial class ImportActionTemplate(EntityMetadataModel entity, ImportModel import, int offered, bool asJob) : CSharpTemplate
{
    private const string Interchange = "global::Pragmatic.Persistence.Interchange";
    private const string Services = "global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions";
    private const string RunType = Interchange + ".ImportRun";
    private const string ResultType = $"global::Pragmatic.Result.Result<{RunType}, global::Pragmatic.Result.IError>";

    private string Entity => $"global::{entity.FullTypeName}";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[Importable] on {entity.TypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(InterchangeNames.ImportAction(entity), "Action", entity.Namespace), ToSourceText());

    protected override bool Validate() => InterchangeNames.Routable(entity) && import.Problems.Length == 0;

    /// <summary>Every column the import reads: the create mutation's, then the update mutation's that the create one has not.</summary>
    public static IReadOnlyList<string> Columns(ImportModel import)
        => import.Create.Members.Select(m => m.Column)
            .Concat(import.Update?.Members.Select(m => m.Column) ?? [])
            .Distinct()
            .ToList();

    public override void RenderFile()
    {
        AppendNamespace(entity.Namespace);
        AppendLine();
        XmlSummary($"SG-generated import of <see cref=\"{Entity}\"/> records from a file, each row written through its mutations.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{entity.BoundaryTypeFullName}>]");
        Class(InterchangeNames.ImportAction(entity), RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"global::Pragmatic.Actions.Abstractions.DomainAction<{RunType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine("private global::Pragmatic.Internationalization.Providers.IStringLocalizer? _localizer;");
        AppendLine();
        XmlSummary("The columns the import reads, as a grid names them.");
        AppendLine($"public static readonly string[] Columns = [{string.Join(", ", Columns(import).Select(c => $"\"{c}\""))}];");
        AppendLine();
        XmlSummary("The uploaded file.");
        AppendLine("public global::System.IO.Stream FileContent { get; init; } = global::System.IO.Stream.Null;");
        XmlSummary("The file's name, whose extension says its format.");
        AppendLine("public string FileName { get; init; } = \"\";");
        XmlSummary("The file's size in bytes.");
        AppendLine("public long FileSize { get; init; }");
        XmlSummary("The file's media type.");
        AppendLine("public string ContentType { get; init; } = \"\";");
        XmlSummary("Judge every row and save none.");
        AppendLine("public bool DryRun { get; init; }");
        AppendLine();
        RenderExecute();
        RenderRead();
        RenderRun();
        RenderCreate();
        if (import.Update is not null)
            RenderUpdate();
    }

    private void RenderExecute()
    {
        AppendLine($"public override async global::System.Threading.Tasks.Task<{ResultType}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"const {Interchange}.InterchangeFormat offered = ({Interchange}.InterchangeFormat){offered};");
            AppendLine($"var format = {Interchange}.InterchangeFormats.OfFile(FileName);");
            AppendLine($"if (!{Interchange}.InterchangeFormats.Offers(offered, format))");
            AppendLine($"    return {ResultType}.Failure({Interchange}.InterchangeRefusedError.FormatNotOffered(format, offered));");
            AppendLine();
            AppendLine("// Read whole before anything is written: the rows are counted against the maximum, and a job needs the bytes it stores.");
            AppendLine("using var buffer = new global::System.IO.MemoryStream();");
            AppendLine("await FileContent.CopyToAsync(buffer, ct).ConfigureAwait(false);");
            AppendLine("buffer.Position = 0;");
            AppendLine("var table = Read(format, buffer);");
            AppendLine("if (table is null)");
            AppendLine($"    return {ResultType}.Failure({Interchange}.InterchangeRefusedError.Unreadable(format, {import.MaxRows}));");
            if (asJob)
            {
                AppendLine();
                AppendLine($"if (!DryRun && table.Rows.Count > {import.JobAboveRows})");
                Block(() =>
                {
                    AppendLine("buffer.Position = 0;");
                    AppendLine($"return {ResultType}.Success(await {InterchangeNames.Qualified(entity, InterchangeNames.ImportJob(entity))}.ScheduleAsync(_services, buffer, FileName, table.Rows.Count, ct).ConfigureAwait(false));");
                });
            }

            AppendLine();
            AppendLine($"var report = await RunAsync(table, DryRun, _services, _localizer, null, internalCalls: false, ct).ConfigureAwait(false);");
            AppendLine($"return {ResultType}.Success(new {RunType}(global::System.Guid.NewGuid(), {Interchange}.ImportRunState.Completed, table.Rows.Count, table.Rows.Count, report));");
        });
        AppendLine();
    }

    /// <summary>The file as a table: JSON always, CSV and XLSX through the readers the module references; null when it cannot be read or is too long.</summary>
    private void RenderRead()
    {
        XmlSummary("The file as headers and rows; null when it is not one of its format, or holds more rows than an import may.");
        AppendLine($"internal static {Interchange}.ImportTable? Read({Interchange}.InterchangeFormat format, global::System.IO.Stream file)");
        Block(() =>
        {
            AppendLine("switch (format)");
            Block(() =>
            {
                if ((offered & 2) != 0)
                {
                    AppendLine($"case {Interchange}.InterchangeFormat.Csv:");
                    Block(() =>
                    {
                        AppendLine("string[] headers;");
                        AppendLine("global::System.Collections.Generic.List<string[]> rows;");
                        AppendLine("try");
                        AppendLine("{");
                        AppendLine("    (headers, rows) = global::Pragmatic.Documents.Csv.CsvReader.Read(file);");
                        AppendLine("}");
                        AppendLine("catch (global::System.FormatException)");
                        AppendLine("{");
                        AppendLine("    return null; // not CSV: the caller answers INTERCHANGE_REFUSED");
                        AppendLine("}");
                        AppendLine($"return rows.Count > {import.MaxRows} ? null : new {Interchange}.ImportTable(headers, rows);");
                    });
                }

                if ((offered & 4) != 0)
                {
                    AppendLine($"case {Interchange}.InterchangeFormat.Xlsx:");
                    Block(() =>
                    {
                        AppendLine("global::Pragmatic.Documents.Spreadsheet.SpreadsheetModel workbook;");
                        AppendLine("try");
                        AppendLine("{");
                        AppendLine("    workbook = global::Pragmatic.Documents.Xlsx.XlsxReader.Read(file);");
                        AppendLine("}");
                        AppendLine("catch (global::System.Exception e) when (e is global::System.InvalidOperationException or global::System.IO.InvalidDataException or global::System.Xml.XmlException)");
                        AppendLine("{");
                        AppendLine("    return null; // not a workbook: the caller answers INTERCHANGE_REFUSED");
                        AppendLine("}");
                        AppendLine("if (workbook.Sheets.Count == 0 || workbook.Sheets[0].Rows.Count == 0)");
                        AppendLine($"    return new {Interchange}.ImportTable([], []);");
                        AppendLine("var sheet = workbook.Sheets[0].Rows;");
                        AppendLine($"if (sheet.Count - 1 > {import.MaxRows})");
                        AppendLine("    return null;");
                        AppendLine($"var names = global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(sheet[0].Cells, c => {Interchange}.ExportCell.Text(c.Value) ?? \"\"));");
                        AppendLine("var cells = new global::System.Collections.Generic.List<string?[]>(sheet.Count - 1);");
                        AppendLine("for (var i = 1; i < sheet.Count; i++)");
                        AppendLine($"    cells.Add(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(sheet[i].Cells, c => {Interchange}.ExportCell.Text(c.Value))));");
                        AppendLine($"return new {Interchange}.ImportTable(names, cells);");
                    });
                }

                AppendLine($"case {Interchange}.InterchangeFormat.Json:");
                AppendLine($"    return {Interchange}.ImportTable.FromJson(file, {import.MaxRows});");
                AppendLine("default:");
                AppendLine("    return null;");
            });
        });
        AppendLine();
    }

    /// <summary>The rows, each through <c>Row</c>; shared by the action and the job.</summary>
    private void RenderRun()
    {
        XmlSummary("Writes, or judges, every row of the table; the job runs the same rows the same way.");
        AppendLine($"internal static global::System.Threading.Tasks.Task<{Interchange}.ImportReport> RunAsync({Interchange}.ImportTable table, bool dryRun, global::System.IServiceProvider services, global::Pragmatic.Internationalization.Providers.IStringLocalizer? localizer, global::System.Func<int, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task>? progress, bool internalCalls, global::System.Threading.CancellationToken ct)");
        AppendLine($"    => {Interchange}.ImportRunner.RunAsync(table, Columns, localizer, \"{InterchangeNames.EntityKey(entity)}\", dryRun, services, Row, {import.BatchSize}, progress, internalCalls, ct);");
        AppendLine();
        AppendLine($"private static async global::System.Threading.Tasks.Task<{Interchange}.ImportRowResult> Row(global::System.Collections.Generic.IReadOnlyList<string?> row, int number, {Interchange}.ImportColumns columns, global::System.IServiceProvider services, bool dryRun, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            if (import is { Update: not null, Key: { } key })
            {
                AppendLine($"var keyCell = {Interchange}.ImportTable.Cell(row, columns[\"{key.Column}\"]);");
                AppendLine($"if (!{Interchange}.ImportCell.IsEmpty(keyCell))");
                Block(() =>
                {
                    AppendLine(key.Kind switch
                    {
                        ImportValueKind.Text => "var key = keyCell!.Trim();",
                        ImportValueKind.Enum => $"if (!{Interchange}.ImportCell.TryEnum<{key.ValueType}>(keyCell, out var key)) return Refused(number, {Interchange}.ImportCell.Unreadable(\"{key.Column}\", keyCell, \"{Shown(key)}\"));",
                        _ => $"if (!{Interchange}.ImportCell.TryRead<{key.ValueType}>(keyCell, out var key)) return Refused(number, {Interchange}.ImportCell.Unreadable(\"{key.Column}\", keyCell, \"{Shown(key)}\"));",
                    });
                    AppendLine($"var existing = await {Services}.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{Entity}>>(services)");
                    AppendLine($"    .FirstOrDefaultAsync({InterchangeNames.Qualified(entity, InterchangeNames.ImportKey(entity.TypeName))}.Matching(key), ct).ConfigureAwait(false);");
                    AppendLine("if (existing is not null)");
                    AppendLine("    return await UpdateAsync(existing, row, number, columns, services, dryRun, ct).ConfigureAwait(false);");
                });
            }

            AppendLine("return await CreateAsync(row, number, columns, services, dryRun, ct).ConfigureAwait(false);");
        });
        AppendLine();
        AppendLine($"private static {Interchange}.ImportRowResult Refused(int number, params {Interchange}.ImportProblem[] problems)");
        AppendLine($"    => new(number, {Interchange}.ImportRowOutcome.Refused, null, problems);");
        AppendLine();
    }
}
