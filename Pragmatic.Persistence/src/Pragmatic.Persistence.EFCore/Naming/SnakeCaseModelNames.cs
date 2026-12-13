using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Pragmatic.Contracts;

namespace Pragmatic.Persistence.EFCore.Naming;

/// <summary>
///     Names, in snake_case, the columns EF Core derived for an application's entities, for a host whose <c>PragmaticNamingConvention</c>
///     is <c>SnakeCase</c>. The generated context calls it at the end of <c>OnModelCreating</c>; an application does not.
/// </summary>
/// <remarks>
///     <para>
///         The generator writes the tables and every column a configuration names itself already in snake_case. A column EF Core derives on
///         its own (a property's, an owned type's <c>Owner_Member</c>, a shadow key's, a discriminator's) is named here, by the rule the
///         generator names the migration schema's columns with (<c>SnakeCaseNames</c>, one file compiled into both), so the table the
///         migrator creates and the columns EF Core reads are the same.
///     </para>
///     <para>
///         A name someone set is left alone: <c>[Column]</c>, <c>HasColumnName</c>, or the application's own <c>OnModelCreatingPartial</c>,
///         which runs after this. Only the listed entities are renamed, with the types they own and the join tables between them: a
///         package's tables (the outbox, the jobs, the audit trail) share the model and keep their names.
///     </para>
///     <para>
///         An index filter names its columns in SQL, so it is rewritten with the columns of its table renamed. An owned type mapped to a
///         JSON column is not renamed: its members are JSON properties, not columns.
///     </para>
/// </remarks>
public static class SnakeCaseModelNames
{
    /// <summary>Renames the derived columns of <paramref name="entities" />, and of what they own, in <paramref name="modelBuilder" />.</summary>
    /// <param name="modelBuilder">The model being built, after every configuration of the context.</param>
    /// <param name="entities">The application's entity types in this context, as the generator lists them.</param>
    public static void Apply(ModelBuilder modelBuilder, IReadOnlyCollection<Type> entities)
    {
        Ensure.Ensure.ThrowIfNull(modelBuilder);
        Ensure.Ensure.ThrowIfNull(entities);

        var own = new HashSet<Type>(entities);
        var renamedByTable = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var renamedTypes = new List<IMutableEntityType>();

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (entityType.IsMappedToJson() || entityType.GetTableName() is not { } table || !Belongs(entityType, own))
                continue;

            if (!renamedByTable.TryGetValue(table, out var renamed))
                renamedByTable[table] = renamed = new Dictionary<string, string>(StringComparer.Ordinal);

            var store = StoreObjectIdentifier.Table(table, entityType.GetSchema());
            foreach (var property in entityType.GetDeclaredProperties())
                Rename(property, store, renamed);
            foreach (var complex in entityType.GetDeclaredComplexProperties())
                Rename(complex.ComplexType, store, renamed);

            renamedTypes.Add(entityType);
        }

        // After every column has its new name: a filter on the root's index can name a column a derived type declares.
        foreach (var entityType in renamedTypes)
        {
            if (!renamedByTable.TryGetValue(entityType.GetTableName()!, out var renamed) || renamed.Count == 0)
                continue;

            foreach (var index in entityType.GetDeclaredIndexes())
            {
                if (index.GetFilter() is { } filter)
                    index.SetFilter(SnakeCaseNames.RenameQuoted(filter, renamed));
            }
        }
    }

    private static void Rename(IMutableComplexType complexType, StoreObjectIdentifier store, Dictionary<string, string> renamed)
    {
        foreach (var property in complexType.GetDeclaredProperties())
            Rename(property, store, renamed);
        foreach (var nested in complexType.GetDeclaredComplexProperties())
            Rename(nested.ComplexType, store, renamed);
    }

    /// <summary>A property's column, renamed unless someone named it.</summary>
    /// <remarks>
    ///     The name is read for the table, not bare: a complex type's member is <c>StreetLine</c> on its own and <c>ShipTo_StreetLine</c> in
    ///     the table, and the second is the one the migration schema derives its column from.
    /// </remarks>
    private static void Rename(IMutableProperty property, StoreObjectIdentifier store, Dictionary<string, string> renamed)
    {
        if (((IConventionProperty)property).GetColumnNameConfigurationSource() is { } source && source != ConfigurationSource.Convention)
            return;

        if (property.GetColumnName(store) is not { } column)
            return;

        var to = SnakeCaseNames.Of(column);
        renamed[column] = to;
        if (!string.Equals(to, column, StringComparison.Ordinal))
            property.SetColumnName(to);
    }

    /// <summary>
    ///     Whether <paramref name="entityType" /> is one of the application's: listed, derived from one listed, owned by one, or the join
    ///     table between listed ones.
    /// </summary>
    private static bool Belongs(IReadOnlyEntityType entityType, HashSet<Type> own)
    {
        for (var type = entityType; type is not null; type = type.BaseType)
        {
            if (!type.HasSharedClrType && own.Contains(type.ClrType))
                return true;
        }

        if (entityType.FindOwnership() is { } ownership)
            return Belongs(ownership.PrincipalEntityType, own);

        // A many-to-many with no join entity of its own: a shared-type entity whose every key points at one of the application's.
        var keys = entityType.GetForeignKeys().ToList();
        return entityType.HasSharedClrType && keys.Count > 0 && keys.All(key => Belongs(key.PrincipalEntityType, own));
    }
}
