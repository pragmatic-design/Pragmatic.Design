namespace Pragmatic.Pdf.Forms;

/// <summary>A field of the tree FDF and XFDF export write: its partial name, its value when it is a terminal field, its kids in order.</summary>
internal sealed class FieldDataNode(string name)
{
    private readonly Dictionary<string, FieldDataNode> _byName = new(StringComparer.Ordinal);

    public string Name { get; } = name;

    public List<FieldDataNode> Children { get; } = [];

    /// <summary>Whether the node is a field that holds a value, possibly none.</summary>
    public bool HasValue { get; set; }

    /// <summary>Whether the value is the name of a button's state, written as a name in FDF.</summary>
    public bool IsState { get; set; }

    public string? Value { get; set; }

    /// <summary>The kid of that partial name, added at the end when there is none yet.</summary>
    public FieldDataNode Child(string partial)
    {
        if (!_byName.TryGetValue(partial, out var child))
        {
            child = new FieldDataNode(partial);
            _byName[partial] = child;
            Children.Add(child);
        }

        return child;
    }
}
