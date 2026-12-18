using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     The columns of an entity's bulk descriptor: every column EF Core maps for it that the generator can name, not only the
///     properties the entity declares.
/// </summary>
/// <remarks>
///     <para>
///         The descriptor used to walk <see cref="EntityMetadataModel.Properties" /> and nothing else. The key, the audit and
///         soft-delete columns, the owner, the scopes and the foreign keys a relation generates are not in that list, so an insert
///         left every one of them out and an upsert by primary key had no column to match on. A value object went out as one
///         parameter of its own CLR type, where EF Core maps one column per member.
///     </para>
///     <para>
///         What the generator cannot name here — an owned type, a discriminator, a foreign key EF Core keeps as a shadow property —
///         is not guessed at: <c>BulkExecutor</c> compares this list with the table EF Core maps and refuses the write when a column
///         is missing, so the gap is an exception and not a row written without it.
///     </para>
/// </remarks>
internal static class BulkDescriptorColumns
{
    private const string Key = "Key";
    private const string LogicKey = "LogicKey";
    private const string Regular = "Regular";
    private const string InsertOnly = "InsertOnly";
    private const string UpdateOnly = "UpdateOnly";
    private const string SoftDelete = "SoftDelete";
    private const string Computed = "Computed";

    public static ImmutableArray<BulkColumnModel> Of(EntityMetadataModel entity, EfCoreProvider provider)
    {
        var columns = new List<BulkColumnModel>();
        var named = new HashSet<string>();
        var declaredKey = entity.KeyColumns.AsImmutableArray();
        var keyColumns = new HashSet<string>(declaredKey.IsDefault ? ImmutableArray<string>.Empty : declaredKey);

        // Every entity but a junction keyed on its own columns has the PersistenceId the generator gives it.
        if (keyColumns.Count == 0)
            Add("PersistenceId", Key);

        foreach (var prop in entity.Properties)
        {
            if (prop.IsNavigation || named.Contains(prop.Name))
                continue;

            if (prop.IsValueObject)
            {
                foreach (var column in prop.ValueObjectColumns)
                {
                    // Money's two halves carry no member name: the column is {Property}_{Member}, as EF Core names it.
                    var member = column.MemberName ?? column.ColumnName.Substring(prop.Name.Length + 1);
                    var access = prop.IsNullable ? "?." : ".";
                    Add($"{prop.Name}.{member}", Regular, $"entity.{prop.Name}{access}{member}");
                }

                continue;
            }

            // PostgreSQL keeps the row version in xmin, a system column nobody writes.
            if (prop.Name == "RowVersion" && entity.IsConcurrencyAware)
            {
                if (provider != EfCoreProvider.PostgreSql)
                    Add(prop.Name, Computed);
                continue;
            }

            Add(prop.Name, RoleOf(prop.Name, prop.IsLogicKey));
        }

        if (entity.IsAuditable)
        {
            Add("CreatedAt", InsertOnly);
            Add("CreatedBy", InsertOnly);
            Add("UpdatedAt", UpdateOnly);
            Add("UpdatedBy", UpdateOnly);
        }

        if (entity.IsSoftDelete)
        {
            Add("IsDeleted", SoftDelete);
            Add("DeletedAt", SoftDelete);
            Add("DeletedBy", SoftDelete);
        }

        // Written as the entity holds them: a set-based write is not judged by the freeze (Persistence docs, "[Freezable]").
        if (entity.IsFreezable)
        {
            Add("IsFrozen", Regular);
            Add("FrozenAt", Regular);
            Add("FrozenBy", Regular);
        }

        // The same for the custom fields: a set-based write is not judged by their definitions (Persistence docs, "[HasCustomFields]").
        if (entity is { HasCustomFields: true, BaseEntityFullTypeName: null })
            Add("CustomFields", Regular);

        // And the display name: a set-based write carries the value the row holds and composes none (Persistence docs, "[HasDisplayName]").
        if (entity is { HasDisplayName: true, BaseEntityFullTypeName: null })
            Add("DisplayName", Regular);

        if (entity.IsOwnedEntity)
            Add("OwnerId", Regular);

        if (entity.IsScopedEntity)
            Add("AccessScopes", Regular);

        // A foreign key is a member of the entity when a relation generated it or the author declared it; otherwise EF Core keeps it
        // as a shadow property, which nothing generated can read, and the executor refuses the table.
        var generatedKeys = new HashSet<string>(entity.GeneratedRelationProperties
            .Where(p => p.Kind == RelationPropertyKind.ForeignKey)
            .Select(p => p.Name));
        var sourceMembers = new HashSet<string>(entity.AllSourceMemberNames);
        foreach (var nav in entity.Navigations)
        {
            if (string.IsNullOrEmpty(nav.ForeignKeyProperty))
                continue;
            if (nav.NavigationType != "ManyToOne" && !(nav.NavigationType == "OneToOne" && !nav.IsPrincipal))
                continue;

            var foreignKey = nav.ForeignKeyProperty!;
            if (generatedKeys.Contains(foreignKey) || sourceMembers.Contains(foreignKey))
                Add(foreignKey, keyColumns.Contains(foreignKey) ? Key : Regular);
        }

        return columns.ToImmutableArray();

        string RoleOf(string name, bool isLogicKey)
        {
            if (keyColumns.Contains(name))
                return Key;
            if (isLogicKey)
                return LogicKey;
            if (entity.IsAuditable && name is "CreatedAt" or "CreatedBy")
                return InsertOnly;
            if (entity.IsAuditable && name is "UpdatedAt" or "UpdatedBy")
                return UpdateOnly;
            if (entity.IsSoftDelete && name is "IsDeleted" or "DeletedAt" or "DeletedBy")
                return SoftDelete;
            return Regular;
        }

        void Add(string path, string role, string? read = null)
        {
            if (!named.Add(path))
                return;
            columns.Add(new BulkColumnModel(path, role, read ?? $"entity.{path}"));
        }
    }
}
