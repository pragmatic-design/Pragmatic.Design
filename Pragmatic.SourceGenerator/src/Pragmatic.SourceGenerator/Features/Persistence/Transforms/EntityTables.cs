using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     The table of every entity of one database, for the keys that point at an entity from elsewhere in its schema.
/// </summary>
/// <remarks>
///     A key names its target by type, so the table comes from the target's model through <see cref="EntityTableName" />. The type's
///     name pluralised was right only until the target declared <c>[Table]</c>: then the constraint named a table the same migration
///     never created.
/// </remarks>
internal sealed class EntityTables
{
    private readonly Dictionary<string, string> _byFullName = new(StringComparer.Ordinal);

    // Null when two entities share a simple name and disagree on the table: the full name is what decides then.
    private readonly Dictionary<string, string?> _bySimpleName = new(StringComparer.Ordinal);

    public EntityTables(IEnumerable<EntityMetadataModel> entities)
    {
        foreach (var entity in entities)
        {
            var table = EntityTableName.Of(entity);
            _byFullName[Unqualified(entity.FullTypeName)] = table;
            _bySimpleName[entity.TypeName] = _bySimpleName.TryGetValue(entity.TypeName, out var seen) && seen != table ? null : table;
        }
    }

    /// <summary>The table of the entity <paramref name="fullTypeName" /> or, without it, <paramref name="typeName" /> names.</summary>
    public string Of(string? fullTypeName, string typeName)
    {
        if (fullTypeName is not null && _byFullName.TryGetValue(Unqualified(fullTypeName), out var byFullName))
            return byFullName;

        var simple = typeName.Contains('.') ? typeName.Substring(typeName.LastIndexOf('.') + 1) : typeName;
        return _bySimpleName.TryGetValue(simple, out var bySimpleName) && bySimpleName is not null
            ? bySimpleName
            : StringHelper.Pluralize(simple);
    }

    private static string Unqualified(string fullTypeName)
        => fullTypeName.StartsWith("global::", StringComparison.Ordinal) ? fullTypeName.Substring("global::".Length) : fullTypeName;
}
