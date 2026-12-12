using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Pragmatic.Persistence.EFCore.Bulk;

/// <summary>
///     Holds the descriptor to the table EF Core maps: every column it names is one EF Core maps, and every column EF Core would
///     write on an insert is one it names.
/// </summary>
/// <remarks>
///     The descriptor is generated, the model is configured, and nothing made the two agree: a descriptor that left out the key, the
///     audit columns and the foreign keys wrote rows without them, and the executor's own tests never saw it because they wrote
///     their descriptors by hand. A column EF Core maps and the descriptor does not reach — an owned type, a discriminator, a
///     foreign key held as a shadow property — is now a refusal on the first bulk write, not a row written without it.
/// </remarks>
public static partial class BulkExecutor
{
    /// <summary>
    ///     The property a descriptor column names: one of the entity's, or <c>{ComplexProperty}.{Member}</c> for a column of a value
    ///     object EF Core maps as a complex type.
    /// </summary>
    private static IProperty? FindMappedProperty(IEntityType entityType, string path)
    {
        var segments = path.Split('.');
        if (segments.Length == 1)
            return entityType.FindProperty(path);

        ITypeBase owner = entityType;
        for (var i = 0; i < segments.Length - 1; i++)
        {
            var complex = owner.FindComplexProperty(segments[i]);
            if (complex is null)
                return null;
            owner = complex.ComplexType;
        }

        return owner.FindProperty(segments[^1]);
    }

    private static void RefuseUncoveredColumns(
        IEntityType entityType,
        StoreObjectIdentifier table,
        (string PropertyName, string ColumnName, BulkColumnRole Role)[] columns)
    {
        var named = new HashSet<string>(columns.Select(c => c.ColumnName), StringComparer.Ordinal);
        var missing = new List<string>();

        CollectUncovered(entityType, table, named, missing);

        foreach (var navigation in entityType.GetNavigations())
        {
            var target = navigation.TargetEntityType;
            if (navigation.ForeignKey.IsOwnership && target.GetTableName() == table.Name && target.GetSchema() == table.Schema)
                missing.Add($"{navigation.Name} (an owned type)");
        }

        if (missing.Count > 0)
            throw new InvalidOperationException(
                $"A bulk write of '{entityType.ClrType.FullName}' cannot write {string.Join(", ", missing)}: the generated descriptor " +
                "does not reach them, and a row written without them would lose them. Write these rows through the unit of work.");
    }

    private static void CollectUncovered(ITypeBase type, StoreObjectIdentifier table, HashSet<string> named, List<string> missing)
    {
        foreach (var property in type.GetProperties())
        {
            // What the database writes itself: a row version, a computed column.
            if (property.ValueGenerated.HasFlag(ValueGenerated.OnUpdate) || property.GetComputedColumnSql() is not null)
                continue;

            var column = property.GetColumnName(table);
            if (column is not null && !named.Contains(column))
                missing.Add(column);
        }

        foreach (var complex in type.GetComplexProperties())
            CollectUncovered(complex.ComplexType, table, named, missing);
    }
}
