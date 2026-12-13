using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Validation;

/// <summary>
///     PRAG0605: <c>[Entity]</c> on a class of this compilation that does not implement <c>IEntity</c>.
/// </summary>
/// <remarks>
///     Such a class is reported and left out of generation. Generated for, it failed to compile in files the author
///     never opened, which hid the one line they had to write.
/// </remarks>
internal static class EntityInterfaceValidator
{
    /// <summary>The entities that implement <c>IEntity</c>: the ones generation may go on with.</summary>
    public static ImmutableArray<EntityMetadataModel> Declared(ImmutableArray<EntityMetadataModel> entities)
        => entities.All(static e => e.HasManualEntityInterface)
            ? entities
            : entities.Where(static e => e.HasManualEntityInterface).ToImmutableArray();

    /// <summary>Reports PRAG0605 at the <c>[Entity]</c> attribute of each entity that lacks the interface.</summary>
    public static void Report(SourceProductionContext context, ImmutableArray<EntityMetadataModel> entities)
    {
        foreach (var entity in entities)
        {
            if (entity.HasManualEntityInterface)
                continue;

            context.ReportDiagnostic(Diagnostic.Create(
                PersistenceDiagnostics.EntityWithoutEntityInterface,
                (entity.EntityAttributeLocation ?? entity.DeclarationLocation)?.ToLocation(),
                entity.TypeName));
        }
    }
}
