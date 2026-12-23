using System.Text;
using Pragmatic.Persistence.Documents.Conversion;
using Pragmatic.Persistence.Documents.Mongo.Bson;

namespace Pragmatic.Persistence.Documents.Planning;

/// <summary>
///     A field an ordering chosen at runtime sorts by, named as each backend stores it (written by the generator, never by a caller): MongoDB's
///     path (<c>_id</c> for the key) and Cosmos DB's (<c>c["id"]</c>), and the path's segments, which a merge across partitions reads back.
/// </summary>
public sealed class DocOrderKey(string mongo, string cosmos, params string[] segments)
{
    public string Mongo { get; } = mongo;

    public string Cosmos { get; } = cosmos;

    /// <summary>The field's segments in a Cosmos DB document (<c>id</c>, not <c>_id</c>).</summary>
    public IReadOnlyList<string> Segments { get; } = segments;

    /// <summary>
    ///     The field under which <see cref="Child" /> picks one key at runtime (a custom field under <c>CustomFields</c>, #1149); null for a key
    ///     that is a field itself.
    /// </summary>
    public string? Parent { get; private init; }

    /// <summary>A key that sorts by one field under <paramref name="parent" />, chosen when the ordering is composed (<see cref="Child" />).</summary>
    public static DocOrderKey Under(string parent) => new(parent, $"c[\"{parent}\"]", parent) { Parent = parent };

    /// <summary>The key of the field <paramref name="key" /> under <see cref="Parent" />, checked as one field's name (<see cref="DocFieldNames" />).</summary>
    public DocOrderKey Child(string key)
    {
        if (Parent is not { } parent)
            throw new InvalidOperationException($"The order key on '{Mongo}' is a field, not a field with keys under it.");
        var name = DocFieldNames.Key(key);
        return new DocOrderKey(parent + "." + name, $"c[\"{parent}\"][\"{name}\"]", parent, name);
    }
}
