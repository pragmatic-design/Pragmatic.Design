using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     Generates <c>Export{Entity}Action</c> (#1142): the rows a DevExpress grid request selects, written as a JSON, CSV or XLSX file and routed as
///     <c>POST /api/{boundary}/{entities}/export?format=</c>.
/// </summary>
/// <remarks>
///     <para>
///         The rows are read a page at a time through the grid adapter's own <c>LoadAsync(repository, options)</c>, the call every engine's
///         adapter has: the filter, the sort and the caller's visibility are the grid's, and a column the grid refuses is refused here too.
///         The total of the first page is judged against the declared maximum before anything is written.
///     </para>
///     <para>
///         The columns are the grid's, in its order, named as the grid names them, then the custom fields the caller may read; each header is
///         its translation under <c>{entity}.{column}</c> when one exists. Every value is read by a member access the generator wrote.
///     </para>
/// </remarks>
internal sealed class ExportActionTemplate(EntityMetadataModel entity, GridExportModel export, int offered) : CSharpTemplate
{
    private const string Interchange = "global::Pragmatic.Persistence.Interchange";
    private const string FileResponse = "global::Pragmatic.Endpoints.Responses.FileResponse";
    private const string ResultType = $"global::Pragmatic.Result.Result<{FileResponse}, global::Pragmatic.Result.IError>";

    private string Entity => $"global::{entity.FullTypeName}";
    private string Grid => string.IsNullOrEmpty(export.Grid.Namespace) ? $"global::{export.Grid.TypeName}" : $"global::{export.Grid.Namespace}.{export.Grid.TypeName}";
    private bool CustomFields => export.Grid.HasCustomFields;
    private string FieldsArgument => CustomFields ? ", customFields" : "";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[GridExport] on {export.Grid.TypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(InterchangeNames.ExportAction(entity), "Action", entity.Namespace), ToSourceText());

    protected override bool Validate() => InterchangeNames.Routable(entity) && offered != 0;

    public override void RenderFile()
    {
        AppendNamespace(entity.Namespace);
        AppendLine();
        XmlSummary($"SG-generated export of the <see cref=\"{Grid}\"/> rows a grid request selects, as a file.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{entity.BoundaryTypeFullName}>]");
        Class(InterchangeNames.ExportAction(entity), RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"global::Pragmatic.Actions.Abstractions.DomainAction<{FileResponse}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine("private global::Pragmatic.Internationalization.Providers.IStringLocalizer? _localizer;");
        if (CustomFields)
            AppendLine("private global::Pragmatic.Identity.ICurrentUser? _caller;");
        AppendLine();
        XmlSummary($"The file's format: {Offered()}.");
        AppendLine("public string Format { get; init; } = \"json\";");
        XmlSummary("The grid's request: its filter and its sort. Its page is ignored: the file holds every row the filter selects.");
        AppendLine("public global::Pragmatic.Persistence.Query.Adapters.DevExpressLoadOptions? LoadOptions { get; init; }");
        AppendLine();
        RenderExecute();
        RenderEach();
        RenderCells();
    }

    private void RenderExecute()
    {
        AppendLine($"public override async global::System.Threading.Tasks.Task<{ResultType}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"const {Interchange}.InterchangeFormat offered = ({Interchange}.InterchangeFormat){offered};");
            AppendLine($"var format = {Interchange}.InterchangeFormats.Parse(Format);");
            AppendLine($"if (!{Interchange}.InterchangeFormats.Offers(offered, format))");
            AppendLine($"    return {ResultType}.Failure({Interchange}.InterchangeRefusedError.FormatNotOffered(format, offered));");
            AppendLine();
            AppendLine($"var repository = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{Entity}>>(_services);");
            if (CustomFields)
                AppendLine($"var customFields = await global::Pragmatic.Persistence.CustomFields.CustomFieldSources.ColumnsAsync(typeof({Entity}), _services, _caller, ct).ConfigureAwait(false);");
            AppendLine($"var first = await {Grid}.LoadAsync(repository, {Interchange}.ExportPages.Page(LoadOptions, 0){FieldsArgument}, ct).ConfigureAwait(false);");
            AppendLine("if (first.IsFailure)");
            AppendLine($"    return {ResultType}.Failure(first.Error!);");
            AppendLine($"if (first.TotalCount > {export.MaxRows})");
            AppendLine($"    return {ResultType}.Failure({Interchange}.InterchangeRefusedError.TooManyRows(first.TotalCount, {export.MaxRows}));");
            AppendLine();
            AppendLine("var headers = new global::System.Collections.Generic.List<string>");
            AppendLine("{");
            var key = InterchangeNames.EntityKey(entity);
            foreach (var field in export.Grid.Fields)
                AppendLine($"    {Interchange}.InterchangeHeaders.Text(_localizer, \"{key}\", \"{field.JsonField}\"),");
            AppendLine("};");
            if (CustomFields)
            {
                AppendLine("foreach (var definition in customFields.Definitions)");
                AppendLine("    headers.Add(global::Pragmatic.Persistence.CustomFields.CustomFieldColumns.Prefix + definition.FieldId);");
            }

            AppendLine();
            AppendLine($"var file = {Interchange}.ExportPages.TemporaryFile();");
            AppendLine("global::Pragmatic.Result.IError? failure;");
            AppendLine("switch (format)");
            Block(RenderFormats);
            AppendLine();
            AppendLine("if (failure is not null)");
            Block(() =>
            {
                AppendLine("await file.DisposeAsync().ConfigureAwait(false);");
                AppendLine($"return {ResultType}.Failure(failure);");
            });
            AppendLine();
            AppendLine("file.Position = 0;");
            AppendLine($"return new {FileResponse}(file, {Interchange}.InterchangeFormats.ContentType(format), \"{InterchangeNames.FileName(entity)}.\" + {Interchange}.InterchangeFormats.Extension(format));");
        });
        AppendLine();
    }

    private void RenderFormats()
    {
        if ((offered & 2) != 0)
        {
            AppendLine($"case {Interchange}.InterchangeFormat.Csv:");
            AppendLine($"    using (var writer = new global::Pragmatic.Documents.Csv.CsvRowWriter(file, headers))");
            AppendLine($"        failure = await EachAsync(repository, first{FieldsArgument}, e => writer.WriteRow(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(Cells(e{FieldsArgument}), {Interchange}.ExportCell.Text))), ct).ConfigureAwait(false);");
            AppendLine("    break;");
        }

        if ((offered & 4) != 0)
        {
            // The workbook is a model the renderer writes whole: it holds at most MaxRows rows, which the total was judged against above.
            AppendLine($"case {Interchange}.InterchangeFormat.Xlsx:");
            Block(() =>
            {
                AppendLine("var rows = new global::System.Collections.Generic.List<object?[]>();");
                AppendLine($"failure = await EachAsync(repository, first{FieldsArgument}, e => rows.Add(global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Select(Cells(e{FieldsArgument}), Spreadsheet))), ct).ConfigureAwait(false);");
                AppendLine("if (failure is null)");
                Block(() =>
                {
                    AppendLine($"var workbook = new global::Pragmatic.Documents.Spreadsheet.SpreadsheetBuilder().Sheet(\"{InterchangeNames.FileName(entity)}\", sheet =>");
                    AppendLine("{");
                    AppendLine("    sheet.HeaderRow(headers.ToArray());");
                    AppendLine("    foreach (var row in rows)");
                    AppendLine("        sheet.Row(row);");
                    AppendLine("}).Build();");
                    AppendLine("global::Pragmatic.Documents.Xlsx.XlsxRenderer.RenderTo(file, workbook);");
                });
                AppendLine("break;");
            });
        }

        AppendLine("default:");
        AppendLine($"    using (var writer = new {Interchange}.JsonRowsWriter(file, headers))");
        AppendLine($"        failure = await EachAsync(repository, first{FieldsArgument}, e => writer.WriteRow(Cells(e{FieldsArgument})), ct).ConfigureAwait(false);");
        AppendLine("    break;");
    }

    /// <summary>Every row the request selects, page after page, each handed to <c>write</c>; the error of a page that cannot be read.</summary>
    private void RenderEach()
    {
        var fields = CustomFields ? ", global::Pragmatic.Persistence.CustomFields.CustomFieldColumns customFields" : "";
        AppendLine($"private async global::System.Threading.Tasks.Task<global::Pragmatic.Result.IError?> EachAsync(global::Pragmatic.Persistence.Repository.IReadRepository<{Entity}> repository, global::Pragmatic.Persistence.Query.Results.PagedResult<{Entity}> first{fields}, global::System.Action<{Entity}> write, global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine("var page = first;");
            AppendLine("for (var index = 1; ; index++)");
            Block(() =>
            {
                AppendLine("foreach (var e in page.Items)");
                AppendLine("    write(e);");
                AppendLine($"if (page.Items.Count < {Interchange}.ExportPages.Size)");
                AppendLine("    return null;");
                AppendLine($"page = await {Grid}.LoadAsync(repository, {Interchange}.ExportPages.Page(LoadOptions, index){FieldsArgument}, ct).ConfigureAwait(false);");
                AppendLine("if (page.IsFailure)");
                AppendLine("    return page.Error;");
            });
        });
        AppendLine();
    }

    /// <summary>A row's values in the headers' order: each grid column by the member access the grid reads it with, then the custom fields.</summary>
    private void RenderCells()
    {
        var fields = CustomFields ? ", global::Pragmatic.Persistence.CustomFields.CustomFieldColumns customFields" : "";
        AppendLine($"private static object?[] Cells({Entity} e{fields})");
        Block(() =>
        {
            AppendLine("var cells = new global::System.Collections.Generic.List<object?>");
            AppendLine("{");
            foreach (var field in export.Grid.Fields)
                AppendLine($"    e.{field.PropertyPath},");
            AppendLine("};");
            if (CustomFields)
            {
                AppendLine("foreach (var definition in customFields.Definitions)");
                AppendLine("    cells.Add(e.CustomFields.TryGetValue(definition.FieldId, out var value) ? value : null);");
            }

            AppendLine("return cells.ToArray();");
        });

        if ((offered & 4) == 0)
            return;
        AppendLine();
        XmlSummary("A value as the workbook holds it: a number, a bool or a date as itself, anything else as the text the CSV and the JSON hold.");
        AppendLine("private static object? Spreadsheet(object? value) => value switch");
        AppendLine("{");
        AppendLine("    null => null,");
        AppendLine("    string or bool or int or long or short or byte or decimal or double or float or global::System.DateTime => value,");
        AppendLine($"    _ => {Interchange}.ExportCell.Text(value),");
        AppendLine("};");
    }

    private string Offered()
    {
        var names = new List<string> { "json" };
        if ((offered & 2) != 0)
            names.Add("csv");
        if ((offered & 4) != 0)
            names.Add("xlsx");
        return string.Join(", ", names);
    }
}
