using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange;

/// <summary>
///     The key lookups (#1142) of the entities an engine serves, as the sources it adds to its shapes: the Sql and documents engines compile a
///     <c>Spec&lt;T&gt;.Where</c> only in the text they bind, so the lookup an import calls is written by the engine that has to compile it.
/// </summary>
internal static class ImportKeySources
{
    public static IEnumerable<(string Hint, string Source)> For(IEnumerable<INamedTypeSymbol> served)
    {
        foreach (var entity in served)
        {
            if (KeyOf(entity) is not { } key)
                continue;
            var template = new ImportKeyTemplate(key);
            yield return (template.Hint, template.ToSourceText().ToString());
        }
    }

    /// <summary>
    ///     The key lookup of an entity marked <c>[Importable&lt;TCreate, TUpdate&gt;(Key = …)]</c>; none for any other entity, or for a key that
    ///     names no readable member, which the import's own transform reports as <c>PRAG0762</c>.
    /// </summary>
    private static ImportKeyModel? KeyOf(INamedTypeSymbol entity)
    {
        var attribute = entity.GetAttributes().FirstOrDefault(a => a.AttributeClass is { MetadataName: "ImportableAttribute`2" } type
                                                                    && type.ContainingNamespace?.ToDisplayString() == "Pragmatic.Persistence.Entity");
        var property = attribute is not null && ImportTransform.Named(attribute, "Key") is string keyName
            ? ImportMembers.Properties(entity, settable: false).FirstOrDefault(p => p.Name == keyName)
            : null;
        if (property is null || ImportMembers.Of(property, isRequired: true) is not { } key)
            return null;

        var ns = entity.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() : "";
        return new ImportKeyModel(ns, entity.Name, entity.ToDisplayString(), key.Name, key.ValueType);
    }
}
