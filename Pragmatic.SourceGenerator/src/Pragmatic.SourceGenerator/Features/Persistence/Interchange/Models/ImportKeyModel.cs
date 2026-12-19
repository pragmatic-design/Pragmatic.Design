namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

/// <summary>The key an update import matches a row on: the entity, its member, and the member's type without its nullability.</summary>
/// <param name="Namespace">The entity's namespace, which the lookup class shares; empty for the global one.</param>
/// <param name="EntityTypeName">The entity's simple name.</param>
/// <param name="EntityFullTypeName">The entity, without <c>global::</c>.</param>
/// <param name="Member">The key member.</param>
/// <param name="ValueType">The type a key is compared as.</param>
internal sealed record ImportKeyModel(string Namespace, string EntityTypeName, string EntityFullTypeName, string Member, string ValueType);
