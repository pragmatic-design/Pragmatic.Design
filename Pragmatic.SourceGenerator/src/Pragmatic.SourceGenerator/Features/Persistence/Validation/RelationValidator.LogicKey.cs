using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Validation;

/// <summary>
///     What a relation to the target's logic key needs (PRAG0657).
/// </summary>
internal static partial class RelationValidator
{
    private const string TenantEntity = "Pragmatic.MultiTenancy.ITenantEntity";
    private const string LookupAttribute = "Pragmatic.Persistence.Entity.LookupAttribute";

    /// <summary>
    ///     <c>ToLogicKey</c> holds the target's logic key in place of its id, which works only where the key identifies one row on its own and every
    ///     feature that reads the relation follows the key it names.
    /// </summary>
    /// <remarks>
    ///     The column refers to one property of the target, so the key is a single property that cannot be null; a per-tenant key is unique only
    ///     with its tenant, which the column does not hold. The rest read the relation by the target's id: a soft delete's rule, a lookup's
    ///     cache, a hierarchy's tree, and a boundary's crossing, whose constraint is left out and whose key is the other boundary's.
    /// </remarks>
    private static void ValidateToLogicKey(
        INamedTypeSymbol entity,
        List<Relation> relations,
        ImmutableArray<RelationDiagnosticModel>.Builder diagnostics)
    {
        foreach (var relation in relations)
        {
            if (!relation.Info.ToLogicKey)
                continue;

            var target = relation.Info.TargetType;
            if (WhyNotToLogicKey(entity, relation.Info, target) is { } reason)
                diagnostics.Add(Create(RelationDiagnosticKind.ToLogicKeyNotSupported, relation.Location, entity.Name, target.Name, reason));
        }
    }

    private static string? WhyNotToLogicKey(INamedTypeSymbol entity, RelationInfo info, INamedTypeSymbol target)
    {
        if (info.PrincipalKey is not { } key)
            return $"'{target.Name}' has no single [LogicKey] property (none, several, or the key declared on the class)";
        if (key.Type.IsReferenceType ? key.NullableAnnotation == NullableAnnotation.Annotated : key.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T)
            return $"its [LogicKey] '{key.Name}' can be null";
        if (target.AllInterfaces.Any(i => i.ToDisplayString() == TenantEntity) && !EntityTransform.CollectLogicKeys(target).Any(p => p.IsGlobal))
            return $"'{target.Name}' is a tenant's entity, and its [LogicKey] is unique within the tenant: declare it with Scope = Global";
        if (info.OnSoftDelete is not null)
            return "OnSoftDelete reads the relation by the target's id";
        if (target.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == LookupAttribute))
            return $"'{target.Name}' is a [Lookup], read from its cache by its id";
        if (SymbolEqualityComparer.Default.Equals(entity, target))
            return "a reference to the entity itself is a tree, read by its id";
        if (IsCrossBoundary(entity, target))
            return $"'{target.Name}' belongs to another boundary, whose key this one does not constrain";
        return null;
    }
}
