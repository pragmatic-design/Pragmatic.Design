using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>Reads <c>[HasCustomFields]</c> on an entity: the entity and the definitions table of its boundary.</summary>
internal static class CustomFieldReader
{
    /// <summary>The entity a <c>[HasCustomFields]</c> marks, from the attribute's target.</summary>
    /// <remarks>
    ///     The feature's predicate admits a class declaration only, so the target is always a named type.
    /// </remarks>
    public static CustomFieldEntityModel Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        var entity = (INamedTypeSymbol)context.TargetSymbol;

        // The same place the option table goes, by the same rule: beside the boundary's class.
        var options = TenantOptionReader.TableOf(entity);
        return new CustomFieldEntityModel(entity.ToDisplayString(), TraitDetector.Detect(entity).IsMultiTenant,
            new CustomFieldTableModel(options.Namespace, options.BoundaryName, options.BoundaryFullTypeName));
    }
}
