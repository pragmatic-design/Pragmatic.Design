using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>The members an <c>[Audited]</c> entity's history records (#1137), off its declaration.</summary>
/// <remarks>
///     <para>
///         The members the author wrote with a setter and a value a column holds: a primitive, a string, an enum, a <c>Guid</c>, a date or a time,
///         and their nullable forms. A navigation, a collection and a value object are not one value, and are left out of the first version; so is a
///         member another output of this generator adds (a trait's, a relation's), which this compilation does not show here. The foreign keys
///         the relations generate are added by the template, from the model that knows them.
///     </para>
///     <para>Declaration order, base types first: the order the values are snapshotted in and compared by.</para>
/// </remarks>
internal static class AuditHistoryReader
{
    private const string NotMapped = "System.ComponentModel.DataAnnotations.Schema.NotMappedAttribute";

    /// <summary>The members <paramref name="type" />'s history records; empty when it is not <c>[Audited]</c>.</summary>
    public static EquatableArray<AuditMemberModel> Read(INamedTypeSymbol type, bool isAudited)
    {
        if (!isAudited)
            return EquatableArray<AuditMemberModel>.Empty;

        var members = ImmutableArray.CreateBuilder<AuditMemberModel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaring in Chain(type))
        {
            foreach (var property in declaring.GetMembers().OfType<IPropertySymbol>())
            {
                if (!IsRecorded(property) || !seen.Add(property.Name))
                    continue;

                var (value, permission) = Declared(property);
                if (value == Omitted)
                    continue;

                var personal = property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.PrivacyPersonalData);
                members.Add(new AuditMemberModel(property.Name, value, permission, personal));
            }
        }

        return members.ToImmutable();
    }

    /// <summary>The value <c>AuditValue.Omitted</c> has: a member declared with it is not recorded.</summary>
    public const int Omitted = 2;

    /// <summary>The members of <paramref name="type" /> marked <c>[AuditHistory]</c>, its own.</summary>
    public static IEnumerable<IPropertySymbol> Marked(INamedTypeSymbol type)
        => type.GetMembers().OfType<IPropertySymbol>().Where(p => AttributeOf(p) is not null);

    private static IEnumerable<INamedTypeSymbol> Chain(INamedTypeSymbol type)
    {
        var chain = new List<INamedTypeSymbol>();
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
            chain.Add(current);
        chain.Reverse();
        return chain;
    }

    /// <summary>Whether the history can record <paramref name="property" />: a public member with a setter and one value a column holds.</summary>
    public static bool IsRecorded(IPropertySymbol property)
        => property is { IsStatic: false, IsIndexer: false, IsImplicitlyDeclared: false, GetMethod: not null, SetMethod: not null }
           && property.DeclaredAccessibility == Accessibility.Public
           && property.Name != "PersistenceId"
           && !property.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == NotMapped)
           && IsScalar(property.Type);

    private static bool IsScalar(ITypeSymbol type)
    {
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable)
            type = nullable.TypeArguments[0];

        if (type.TypeKind == TypeKind.Enum)
            return true;

        switch (type.SpecialType)
        {
            case SpecialType.System_Boolean:
            case SpecialType.System_Char:
            case SpecialType.System_SByte:
            case SpecialType.System_Byte:
            case SpecialType.System_Int16:
            case SpecialType.System_UInt16:
            case SpecialType.System_Int32:
            case SpecialType.System_UInt32:
            case SpecialType.System_Int64:
            case SpecialType.System_UInt64:
            case SpecialType.System_Single:
            case SpecialType.System_Double:
            case SpecialType.System_Decimal:
            case SpecialType.System_String:
            case SpecialType.System_DateTime:
                return true;
        }

        return type.ToDisplayString() is "System.Guid" or "System.DateTimeOffset" or "System.DateOnly" or "System.TimeOnly" or "System.TimeSpan";
    }

    /// <summary>The <c>AuditValue</c> and the read permission <paramref name="property" />'s <c>[AuditHistory]</c> declares: Full and none without one.</summary>
    public static (int Value, string? Permission) Declared(IPropertySymbol property)
    {
        if (AttributeOf(property) is not { } attribute)
            return (0, null);

        var value = attribute.ConstructorArguments.Length > 0 && attribute.ConstructorArguments[0].Value is int declared ? declared : 0;
        string? permission = null;
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == "ReadPermission" && argument.Value.Value is string text && text.Length > 0)
                permission = text;
        }

        return (value, permission);
    }

    private static AttributeData? AttributeOf(IPropertySymbol property)
        => property.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == AttributeNames.AuditHistory);
}
