using System.Collections;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Documents.Templating.Expressions;
using Pragmatic.Documents.Templates.Nodes;

namespace Pragmatic.Documents.Templates;

/// <summary>Tables: static rows, rows bound to data, and those rows made on demand (<see cref="WithLazyRows" />).</summary>
public sealed partial class DocumentTemplateResolver
{
    private async ValueTask<TableNode> ResolveTableAsync(
        TableTemplate tbl, TemplateDataContext data, CancellationToken ct, int partialDepth)
    {
        TableRow? header = tbl.Header is not null
            ? await ResolveTableRowAsync(tbl.Header, data, ct, partialDepth)
            : null;

        // A DataSource without a RowTemplate (or vice versa) is a misconfiguration: the
        // author asked for dynamic rows but gave no way to render them (or the reverse).
        // Silently falling back to static rows would render nothing — surface it instead.
        if ((tbl.DataSource is not null) != (tbl.RowTemplate is not null))
            throw new TemplateParseException(
                "Table template misconfiguration: DataSource and RowTemplate must be set together. " +
                $"DataSource={(tbl.DataSource is null ? "null" : $"'{tbl.DataSource}'")}, " +
                $"RowTemplate={(tbl.RowTemplate is null ? "null" : "set")}.");

        IReadOnlyList<TableRow> rows;
        if (tbl.DataSource is not null && tbl.RowTemplate is not null)
        {
            var collection = await data.ResolveCollectionAsync(tbl.DataSource, ct);
            if (collection is null)
                rows = [];
            else if (_lazyRows)
                rows = await LazyRowsAsync(collection, tbl.RowTemplate, data, ct, partialDepth);
            else
                rows = await BoundRowsAsync(collection, tbl.RowTemplate, data, ct, partialDepth);
        }
        else
        {
            var resolved = new List<TableRow>(tbl.Rows.Count);
            foreach (var row in tbl.Rows)
                resolved.Add(await ResolveTableRowAsync(row, data, ct, partialDepth));
            rows = resolved;
        }

        return new TableNode
        {
            Columns = tbl.Columns,
            Header = header,
            Rows = rows,
            RepeatHeader = tbl.RepeatHeader
        };
    }

    private async ValueTask<List<TableRow>> BoundRowsAsync(
        IEnumerable collection, TableRowTemplate rowTemplate, TemplateDataContext data, CancellationToken ct, int partialDepth)
    {
        var rows = new List<TableRow>();
        foreach (var item in collection)
            rows.Add(await ResolveTableRowAsync(rowTemplate, data.CreateChildScope("item", item), ct, partialDepth));
        return rows;
    }

    /// <summary>
    ///     The rows as a <see cref="LazyTableRows" />. Everything a row could wait for is fetched here, while waiting is
    ///     still allowed: the async sources its paths start from, and the partials it includes (and theirs). The rows are
    ///     then made by a resolver that holds those partials and no provider, so a row resolves without waiting.
    /// </summary>
    private async ValueTask<LazyTableRows> LazyRowsAsync(
        IEnumerable collection, TableRowTemplate rowTemplate, TemplateDataContext data, CancellationToken ct, int partialDepth)
    {
        var items = collection as IList ?? collection.Cast<object?>().ToList();

        var references = new TemplateReferences();
        references.Add(rowTemplate);
        var rowResolver = new DocumentTemplateResolver(_pipes);
        foreach (var (name, partial) in _partials)
            rowResolver._partials[name] = partial;
        await FetchPartialsAsync(references, rowResolver._partials, ct);
        foreach (var root in references.Roots)
            await data.PrimeAsync(root, ct);

        return new LazyTableRows(items, item =>
        {
            var pending = rowResolver.ResolveTableRowAsync(rowTemplate, data.CreateChildScope("item", item), ct, partialDepth);
            if (!pending.IsCompleted)
                throw new InvalidOperationException(
                    "A lazy table row waited for data that was not fetched before the model was returned. " +
                    "Every async source and partial a row template names is fetched beforehand; this one was missed.");
            return pending.GetAwaiter().GetResult();
        });
    }

    /// <summary>
    ///     Fetches every partial <paramref name="references" /> names that <paramref name="partials" /> lacks, and the
    ///     partials those include, adding what each one reads to <paramref name="references" />.
    /// </summary>
    private async ValueTask FetchPartialsAsync(
        TemplateReferences references, Dictionary<string, DocumentPartialTemplate> partials, CancellationToken ct)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var depth = 0; depth <= _maxPartialDepth; depth++)
        {
            var pending = references.Partials.Where(seen.Add).ToList();
            if (pending.Count == 0)
                return;
            foreach (var name in pending)
            {
                if (!partials.TryGetValue(name, out var partial) && _partialProvider is not null)
                {
                    partial = await _partialProvider.GetAsync(name, ct);
                    if (partial is not null)
                        partials[name] = partial;
                }

                // A partial nobody has is reported when the row that includes it is read, as an eager resolve reports it.
                if (partial is not null)
                    references.Add(partial.Content);
            }
        }
    }

    private async ValueTask<TableRow> ResolveTableRowAsync(
        TableRowTemplate rowTemplate, TemplateDataContext data, CancellationToken ct, int partialDepth)
    {
        var cells = new List<TableCell>();
        foreach (var cellTemplate in rowTemplate.Cells)
        {
            cells.Add(new TableCell
            {
                Content = await ResolveNodesAsync(cellTemplate.Content, data, ct, partialDepth),
                ColSpan = cellTemplate.ColSpan,
                RowSpan = cellTemplate.RowSpan
            });
        }
        return new TableRow { Cells = cells };
    }
}
