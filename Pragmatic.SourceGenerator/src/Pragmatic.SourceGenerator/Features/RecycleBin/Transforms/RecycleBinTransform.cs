using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Compositions.Enrichers;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Transforms;

/// <summary>Reads <c>[RecycleBin]</c> on a boundary class into a <see cref="RecycleBinModel" />.</summary>
internal static class RecycleBinTransform
{
    private const string DefaultCron = "0 3 * * *";

    public static RecycleBinModel Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        // [RecycleBin] targets classes only, and the pipeline calls this for a type that carries it: a cast that fails is a broken
        // invariant, to be reported by the generator's failure rather than turned into a bin that silently never appears.
        var boundary = (INamedTypeSymbol)context.TargetSymbol;

        var retentionDays = 0;
        var cron = DefaultCron;
        foreach (var argument in context.Attributes[0].NamedArguments)
        {
            switch (argument.Key)
            {
                case "RetentionDays" when argument.Value.Value is int days:
                    retentionDays = days;
                    break;
                case "PurgeCron" when argument.Value.Value is string schedule && !string.IsNullOrWhiteSpace(schedule):
                    cron = schedule;
                    break;
            }
        }

        var shortName = BoundaryOwnershipReader.StripBoundarySuffix(boundary.Name);
        var isBoundary = boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.Boundary);
        var types = isBoundary
            ? TypesOf(boundary, shortName, ct)
            : EquatableArray<RecycleBinTypeModel>.Empty;

        return new RecycleBinModel
        {
            Namespace = boundary.ContainingNamespace.IsGlobalNamespace ? "" : boundary.ContainingNamespace.ToDisplayString(),
            BoundaryFullTypeName = boundary.ToDisplayString(),
            BoundaryShortName = shortName,
            Slug = shortName.ToLowerInvariant(),
            RetentionDays = retentionDays,
            PurgeCron = cron,
            Types = types,
            IsOnBoundary = isBoundary,
            LocationInfo = LocationInfo.From(boundary.Locations.Length > 0 ? boundary.Locations[0] : null),
        };
    }

    private static EquatableArray<RecycleBinTypeModel> TypesOf(INamedTypeSymbol boundary, string shortName, CancellationToken ct)
    {
        var restores = RecycleBinRestores.HandWritten(boundary.ContainingAssembly, ct);
        var entities = TraitPropertyResolver.EntitiesOfBoundary(boundary.ContainingAssembly, boundary.ToDisplayString());
        var keys = new Dictionary<INamedTypeSymbol, ImmutableArray<ParentForeignKey>>(SymbolEqualityComparer.Default);
        foreach (var entity in entities)
            keys[entity] = TraitPropertyResolver.GetParentForeignKeys(entity);
        var joins = JoinEntities(entities);
        var builder = new List<(INamedTypeSymbol Entity, RecycleBinTypeModel Model)>();

        foreach (var entity in entities)
        {
            // The bin lifts the generated filter by name to see a deleted row: an entity without it has nothing the bin can read.
            if (!SoftDeleteEnricher.HasGeneratedSoftDeleteFilter(entity))
                continue;

            // ASSUMPTION: a join entity's row is a link between two records, not a record someone deleted: nobody looks for it in a bin.
            if (joins.Contains(entity))
                continue;

            var (restore, reason) = RecycleBinRestores.Of(entity, restores);
            builder.Add((entity, new RecycleBinTypeModel
            {
                TypeName = entity.Name,
                FullTypeName = entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                ReadPermission = PermissionNaming.ValueForEntityMember(shortName.ToLowerInvariant(), entity.Name, PermissionNaming.ReadVerb),
                RestoreMutationFullTypeName = restore,
                NotRestorableReason = reason,
                Parents = SoftDeleteEnricher.RestoreParents(entity),
                Referrers = ReferrersOf(entity, keys),
            }));
        }

        return ChildrenFirst(builder, keys).ToImmutableArray();
    }

    /// <summary>The join entities the boundary's many-to-many relations name (<c>[Relation.ManyToMany&lt;Amenity, RoomTypeAmenity&gt;]</c>).</summary>
    private static HashSet<INamedTypeSymbol> JoinEntities(ImmutableArray<INamedTypeSymbol> entities)
    {
        var joins = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var entity in entities)
        {
            foreach (var attribute in entity.GetAttributes())
            {
                if (RelationDetection.ClassifyRelationAttribute(attribute)?.JoinEntityType is { } join)
                    joins.Add(join);
            }
        }

        return joins;
    }

    private static EquatableArray<RecycleBinReferrerModel> ReferrersOf(
        INamedTypeSymbol entity, Dictionary<INamedTypeSymbol, ImmutableArray<ParentForeignKey>> keys)
    {
        var builder = ImmutableArray.CreateBuilder<RecycleBinReferrerModel>();
        foreach (var pair in keys)
        {
            foreach (var key in pair.Value)
            {
                if (!SymbolEqualityComparer.Default.Equals(key.Parent, entity))
                    continue;

                builder.Add(new RecycleBinReferrerModel
                {
                    FullTypeName = pair.Key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
                    ForeignKeyPropertyName = key.Name,
                    KeyMember = key.PrincipalKey ?? "PersistenceId",
                    IsSoftDelete = SoftDeleteEnricher.HasGeneratedSoftDeleteFilter(pair.Key),
                });
            }
        }

        return builder.ToImmutable();
    }

    /// <summary>
    ///     The types with every child before its parent, so the purge deletes the rows that point before the rows pointed at and each save
    ///     satisfies the foreign keys. A cycle keeps the declaration order for what is left of it.
    /// </summary>
    private static IEnumerable<RecycleBinTypeModel> ChildrenFirst(
        List<(INamedTypeSymbol Entity, RecycleBinTypeModel Model)> types,
        Dictionary<INamedTypeSymbol, ImmutableArray<ParentForeignKey>> keys)
    {
        var pending = types.ToList();
        while (pending.Count > 0)
        {
            // A type is ready when no other pending type points at it.
            var index = pending.FindIndex(candidate => !pending.Any(other =>
                !SymbolEqualityComparer.Default.Equals(other.Entity, candidate.Entity)
                && keys[other.Entity].Any(k => SymbolEqualityComparer.Default.Equals(k.Parent, candidate.Entity))));
            if (index < 0)
                index = 0;

            var ready = pending[index];
            pending.RemoveAt(index);
            yield return ready.Model;
        }
    }
}
