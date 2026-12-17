using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Actions.Transforms;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Transforms;

/// <summary>
///     Which restore the bin dispatches to for each type of a boundary, and why it has none when it has none.
/// </summary>
/// <remarks>
///     The bin generates no restore of its own: it calls the one the boundary already has, written by hand or scaffolded by
///     <c>[Resource]</c>, so a row comes back the same way through the bin as through the type's own route.
/// </remarks>
internal static class RecycleBinRestores
{
    /// <summary><c>ResourceCapabilities.Restore</c>.</summary>
    private const int RestoreCapability = 64;

    /// <summary>The restore mutations written by hand in the assembly, by the entity they restore; the first by name wins.</summary>
    public static IReadOnlyDictionary<INamedTypeSymbol, INamedTypeSymbol> HandWritten(IAssemblySymbol assembly, CancellationToken ct)
    {
        var found = new List<(INamedTypeSymbol Entity, INamedTypeSymbol Mutation)>();
        Collect(assembly.GlobalNamespace);

        var byEntity = new Dictionary<INamedTypeSymbol, INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var (entity, mutation) in found.OrderBy(f => f.Mutation.ToDisplayString(), StringComparer.Ordinal))
        {
            if (!byEntity.ContainsKey(entity))
                byEntity[entity] = mutation;
        }

        return byEntity;

        void Collect(INamespaceSymbol ns)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var member in ns.GetMembers())
            {
                switch (member)
                {
                    case INamespaceSymbol nested:
                        Collect(nested);
                        break;
                    case INamedTypeSymbol type when MutationTransform.RestoredEntityOf(type) is { } entity:
                        found.Add((entity, type));
                        break;
                }
            }
        }
    }

    /// <summary>
    ///     The restore the bin dispatches to: one written by hand first, since it is there for a reason the scaffold does not know
    ///     (<c>RestoreEmployeeMutation</c> reinstates); the <c>[Resource]</c> scaffold otherwise.
    /// </summary>
    public static (string? Restore, string? Reason) Of(
        INamedTypeSymbol entity, IReadOnlyDictionary<INamedTypeSymbol, INamedTypeSymbol> handWritten)
    {
        if (handWritten.TryGetValue(entity, out var mutation))
        {
            var problem = WhatTheBinCannotSupply(mutation);
            return problem is null
                ? (mutation.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), null)
                : (null, problem);
        }

        if (ResourceRestores(entity))
        {
            var ns = entity.ContainingNamespace.IsGlobalNamespace ? "" : entity.ContainingNamespace.ToDisplayString() + ".";
            return ($"global::{ns}{Resource.Transforms.ResourceMutationModelBuilder.TypeNameFor(entity.Name, "Restore")}", null);
        }

        return (null, "the boundary has no restore for it: neither [Resource] with ResourceCapabilities.Restore nor a [Mutation(Mode = MutationMode.Restore)]");
    }

    /// <summary>
    ///     Why the bin cannot build the restore mutation from the row's key alone, or null when it can: an <c>Id</c> of type
    ///     <see cref="Guid" /> and nothing else required.
    /// </summary>
    private static string? WhatTheBinCannotSupply(INamedTypeSymbol mutation)
    {
        var id = mutation.GetMembers("Id").OfType<IPropertySymbol>().FirstOrDefault();
        if (id is null || id.Type.ToDisplayString() != "System.Guid")
            return $"its restore '{mutation.Name}' does not take the row's key as a Guid 'Id'";

        foreach (var property in mutation.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsRequired && property.Name != "Id")
                return $"its restore '{mutation.Name}' requires '{property.Name}', which the bin cannot supply";
        }

        return null;
    }

    private static bool ResourceRestores(INamedTypeSymbol entity)
    {
        foreach (var attribute in entity.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() != AttributeNames.Resource)
                continue;

            foreach (var argument in attribute.NamedArguments)
            {
                if (argument is { Key: "Capabilities", Value.Value: int capabilities } && (capabilities & RestoreCapability) != 0)
                    return true;
            }
        }

        return false;
    }
}
