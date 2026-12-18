using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     The tokens a <c>[HasDisplayName]</c> entity's patterns may name: its own scalar members (<c>@Code</c>), the scalar members of each direct
///     parent (<c>@Category.Title</c>) and the count of each direct child collection (<c>@RoomTypes.Count</c>). Nothing deeper: a pattern a tenant
///     writes runs on every save of the record and in a trigger on each table it reads, so what it may read is fixed here.
/// </summary>
internal static class DisplayNameTokens
{
    /// <summary>The tokens of <paramref name="entity" />, the record's first, then each relation's in declaration order.</summary>
    public static List<DisplayNameTokenModel> Of(INamedTypeSymbol entity)
    {
        var tokens = new List<DisplayNameTokenModel>();
        foreach (var (name, kind) in Scalars(entity))
            tokens.Add(new DisplayNameTokenModel(name, kind, Column(entity, name)));

        foreach (var relation in TraitPropertyResolver.GetDisplayNameRelations(entity))
        {
            var table = Table(relation.Target);
            if (relation.IsChildren)
            {
                tokens.Add(new DisplayNameTokenModel(relation.Navigation + ".Count", "Count", Column(entity, "Id"), table,
                    ForeignKey: Column(relation.Target, relation.ForeignKey)));
                continue;
            }

            var key = Column(relation.Target, relation.PrincipalKey ?? "Id");
            var foreignKey = Column(entity, relation.ForeignKey);
            foreach (var (name, kind) in Scalars(relation.Target))
                tokens.Add(new DisplayNameTokenModel(relation.Navigation + "." + name, kind, Column(relation.Target, name), table, key, foreignKey));
        }

        return tokens;
    }

    /// <summary>The navigation names of <paramref name="entity" />'s relations, any depth's first segment: a second segment naming one is too deep.</summary>
    public static HashSet<string> Navigations(INamedTypeSymbol entity)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var navigation in TraitPropertyResolver.GetRelationNavigations(entity))
            names.Add(navigation.Name);
        foreach (var relation in TraitPropertyResolver.GetDisplayNameRelations(entity))
            names.Add(relation.Navigation);
        return names;
    }

    /// <summary>The table of <paramref name="type" /> under both conventions.</summary>
    public static DisplayNameColumn Table(INamedTypeSymbol type)
        => new(EntityTableName.Of(type).Name, EntityTableName.Of(type, snakeCase: true).Name);

    /// <summary>The column of <paramref name="member" /> on <paramref name="type" /> under both conventions; <c>Id</c> is the key column.</summary>
    public static DisplayNameColumn Column(INamedTypeSymbol type, string member)
        => new(PragmaticQuery.ColumnOf(type, member), PragmaticQuery.ColumnOf(type, member, snakeCase: true));

    /// <summary>
    ///     The members of <paramref name="type" /> a token reads, with the way each is written: text, numbers, dates, keys and localized text, and
    ///     the key as <c>Id</c>. A navigation, a collection, a flag and an enum are not tokens (an enum would read as its number).
    /// </summary>
    private static IEnumerable<(string Name, string Kind)> Scalars(INamedTypeSymbol type)
    {
        yield return ("Id", "Guid");
        var seen = new HashSet<string>(StringComparer.Ordinal) { "Id", "PersistenceId", "TenantId", TraitPropertyResolver.DisplayNameMember, TraitPropertyResolver.CustomFieldsMember };
        for (INamedTypeSymbol? current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            foreach (var member in current.GetMembers())
            {
                if (member is not IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false, IsIndexer: false } property
                    || !seen.Add(property.Name))
                    continue;
                if (KindOf(property.Type) is { } kind)
                    yield return (property.Name, kind);
            }
        }
    }

    private static string? KindOf(ITypeSymbol type)
    {
        if (LocalizedStringType.Matches(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString()))
            return "Localized";
        var underlying = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;
        if (underlying.TypeKind == TypeKind.Enum)
            return null;
        switch (underlying.SpecialType)
        {
            case SpecialType.System_String:
                return "Text";
            case SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_Int32 or SpecialType.System_Int64
                or SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single:
                return "Number";
            case SpecialType.System_DateTime:
                return "Date";
        }

        return underlying.ToDisplayString() switch
        {
            "System.Guid" => "Guid",
            "System.DateTimeOffset" or "System.DateOnly" => "Date",
            _ => null,
        };
    }
}
