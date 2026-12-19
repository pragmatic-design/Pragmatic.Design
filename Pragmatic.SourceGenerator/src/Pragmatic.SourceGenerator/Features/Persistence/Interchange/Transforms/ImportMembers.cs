using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Transforms;

/// <summary>
///     The members a cell can fill (#1142), as the import's transform and the engines' key lookup both read them: a member whose type no cell is
///     read as is not one, and the caller says what that means for its declaration.
/// </summary>
internal static class ImportMembers
{
    /// <summary>
    ///     The public instance properties, the type's own and its bases' short of the framework's: with <paramref name="settable" /> only those a
    ///     caller can give a value, as a mutation's members are given one.
    /// </summary>
    public static IEnumerable<IPropertySymbol> Properties(ITypeSymbol type, bool settable)
    {
        var seen = new HashSet<string>();
        for (var current = type; current is not null && !IsFramework(current); current = current.BaseType)
        {
            foreach (var property in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (property is { IsStatic: false, IsIndexer: false, DeclaredAccessibility: Accessibility.Public }
                    && (!settable || property.SetMethod?.DeclaredAccessibility == Accessibility.Public)
                    && seen.Add(property.Name))
                    yield return property;
            }
        }
    }

    /// <summary>The member as a cell fills it; null when its type is not one a cell is read as.</summary>
    public static ImportMemberModel? Of(IPropertySymbol property, bool isRequired)
    {
        var type = property.Type;
        var nullable = type.NullableAnnotation == NullableAnnotation.Annotated;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped)
        {
            type = wrapped.TypeArguments[0];
            nullable = true;
        }

        var kind = type.SpecialType == SpecialType.System_String ? ImportValueKind.Text
            : type.TypeKind == TypeKind.Enum ? ImportValueKind.Enum
            : IsParsable(type) ? ImportValueKind.Parsable
            : (ImportValueKind?)null;
        if (kind is null)
            return null;

        var valueType = kind == ImportValueKind.Text ? "string" : type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new ImportMemberModel(property.Name, Camel(property.Name), valueType, kind.Value, isRequired, nullable);
    }

    private static bool IsFramework(ITypeSymbol type)
        => type.SpecialType == SpecialType.System_Object || type.ContainingNamespace?.ToDisplayString().StartsWith("Pragmatic.Actions", StringComparison.Ordinal) == true;

    private static bool IsParsable(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_Boolean or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_Int32 or SpecialType.System_Int64
            or SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single or SpecialType.System_DateTime => true,
        _ => type.ContainingNamespace?.ToDisplayString() == "System"
             && type.Name is "Guid" or "DateTimeOffset" or "DateOnly" or "TimeOnly" or "TimeSpan",
    };

    private static string Camel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name.Substring(1);
}
