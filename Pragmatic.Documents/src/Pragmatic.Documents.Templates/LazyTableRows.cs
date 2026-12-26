using System.Collections;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Templates;

/// <summary>
///     The rows of a table bound to data, made when they are read and never kept: the count is the collection's,
///     row <c>i</c> is resolved from item <c>i</c> each time it is asked for. A renderer reads a table's rows once, so a
///     report holds one row of its model at a time instead of all of them.
/// </summary>
internal sealed class LazyTableRows(IList items, Func<object?, TableRow> make) : IReadOnlyList<TableRow>
{
    public int Count => items.Count;

    public TableRow this[int index] => make(items[index]);

    public IEnumerator<TableRow> GetEnumerator()
    {
        for (var i = 0; i < items.Count; i++)
            yield return make(items[i]);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
