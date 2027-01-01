using Pragmatic.Documents.Templates.Nodes;
using Pragmatic.Documents.Templating.Expressions;

namespace Pragmatic.Documents.Templates;

/// <summary>
///     What a piece of template reads from outside itself: the first segment of every path it names (a data source,
///     or a name a <c>$for</c> binds), and the partials it includes. A lazy row is made synchronously, so whatever of
///     this is asynchronous is fetched before the rows are handed out.
/// </summary>
internal sealed class TemplateReferences
{
    public HashSet<string> Roots { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Partials { get; } = new(StringComparer.Ordinal);

    public void Add(TableRowTemplate row)
    {
        foreach (var cell in row.Cells)
            Add(cell.Content);
    }

    public void Add(IReadOnlyList<DocumentNodeTemplate> nodes)
    {
        foreach (var node in nodes)
            Add(node);
    }

    private void Add(DocumentNodeTemplate node)
    {
        if (node.Directives?.If is { } condition)
            Add(ExpressionParser.ParseExpression(condition));
        if (node.Directives?.For is { } loop)
        {
            var parts = loop.Split(" in ", 2, StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
                AddPath(parts[1]);
        }

        switch (node)
        {
            case TextTemplate t:
                AddText(t.Content);
                break;
            case HeadingTemplate h:
                AddText(h.Content);
                break;
            case ParagraphTemplate p:
                Add(p.Children);
                break;
            case ContainerTemplate c:
                Add(c.Children);
                break;
            case ImageTemplate img:
                AddText(img.Source);
                if (img.Alt is not null)
                    AddText(img.Alt);
                break;
            case BarcodeTemplate bc:
                AddText(bc.Value);
                break;
            case TableTemplate tbl:
                if (tbl.DataSource is not null)
                    AddPath(tbl.DataSource);
                if (tbl.Header is not null)
                    Add(tbl.Header);
                if (tbl.RowTemplate is not null)
                    Add(tbl.RowTemplate);
                foreach (var row in tbl.Rows)
                    Add(row);
                break;
            case ListTemplate lst:
                if (lst.DataSource is not null)
                    AddPath(lst.DataSource);
                if (lst.ItemTemplate is not null)
                    Add(lst.ItemTemplate.Content);
                foreach (var item in lst.Items)
                    Add(item.Content);
                break;
            case ForEachTemplate fe:
                AddPath(fe.DataSource);
                Add(fe.Children);
                break;
            case PartialTemplate pt:
                Partials.Add(pt.Name);
                break;
            case FieldTemplate { Format: { } format }:
                AddText(format);
                break;
        }
    }

    private void AddText(string text)
    {
        if (text.Contains("{{", StringComparison.Ordinal))
            Add(ExpressionParser.ParseTemplate(text));
    }

    private void AddPath(string path)
    {
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        Roots.Add(dot < 0 ? path : path[..dot]);
    }

    private void Add(TemplateExpression expression)
    {
        switch (expression)
        {
            case PropertyAccessExpression prop:
                AddPath(prop.Path);
                break;
            case AggregateExpression agg:
                AddPath(agg.CollectionPath);
                break;
            case PipeExpression pipe:
                Add(pipe.Input);
                break;
            case BinaryExpression bin:
                Add(bin.Left);
                Add(bin.Right);
                break;
            case TernaryExpression tern:
                Add(tern.Condition);
                Add(tern.TrueValue);
                Add(tern.FalseValue);
                break;
            case NullCoalescingExpression nc:
                Add(nc.Left);
                Add(nc.Right);
                break;
            case InterpolatedStringExpression interp:
                foreach (var segment in interp.Segments)
                {
                    if (segment is ExpressionSegment part)
                        Add(part.Expression);
                }

                break;
            case TranslateExpression tr when tr.Params is not null:
                foreach (var value in tr.Params.Values)
                    Add(value);
                break;
        }
    }
}
