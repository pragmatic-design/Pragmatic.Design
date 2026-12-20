using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

/// <summary>
///     Reads <c>[Reportable]</c>: on a property, the property; on an entity class, a path, <c>Member</c> or <c>Reference.Member</c>. Each
///     member's kind is decided here from its type, so the catalog writes typed reads and nothing is resolved at runtime.
/// </summary>
/// <remarks>
///     A member this generator adds to the entity (<c>CreatedAt</c> of <c>[Auditable]</c>, a navigation of <c>[Relation.ManyToOne]</c>) is not on
///     the symbol yet: it is found through <see cref="TraitPropertyResolver.GetGeneratedProperties" />, the list every feature reads for it.
/// </remarks>
internal static class ReportableTransform
{
    private const string EntityInterface = "Pragmatic.Persistence.Entity.IEntity";

    public static ReportableModel Read(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        var entity = context.TargetSymbol as INamedTypeSymbol ?? context.TargetSymbol.ContainingType;
        var fields = new List<ReportFieldModel>();
        var problems = new List<ReportProblem>();
        var isEntity = entity.AllInterfaces.Any(static i => i.ToDisplayString() == EntityInterface);

        foreach (var attribute in context.Attributes)
        {
            var location = LocationInfo.From(attribute.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation()
                                             ?? context.TargetSymbol.Locations.FirstOrDefault());
            var path = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
            var name = Named(attribute, "Name");
            var permission = Named(attribute, "ReadPermission");
            var member = context.TargetSymbol is IPropertySymbol p ? p.Name : path ?? "";

            if (!isEntity)
            {
                problems.Add(new ReportProblem(member, $"'{entity.Name}' is not an entity (it does not implement IEntity)", location));
                continue;
            }

            var resolved = context.TargetSymbol is IPropertySymbol property
                ? path is null
                    ? Resolve(new Member(property.Name, property.Type, null, false), $"row.{property.Name}", name ?? property.Name, permission)
                    : Refuse("a path is given on the entity class, not on a property")
                : Through(entity, path, name, permission);
            if (resolved.Field is { } field)
                fields.Add(field);
            else
                problems.Add(new ReportProblem(member, resolved.Problem!, location));
        }

        return new ReportableModel(
            entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), entity.Name, fields.ToEquatableArray(), problems.ToEquatableArray(),
            PersistenceEngineMarker.NamedFor(entity));
    }

    /// <summary><c>Member</c> or <c>Reference.Member</c> on <paramref name="entity" />: a member of its own, or one of what a single reference points at.</summary>
    private static Resolved Through(INamedTypeSymbol entity, string? path, string? name, string? permission)
    {
        var parts = (path ?? "").Split('.');
        if (parts.Length is < 1 or > 2 || parts.Any(static s => s.Length == 0))
            return Refuse("on the entity class, the attribute names a member, or a reference and one of its members (Reference.Member): one reference away");

        if (parts.Length == 1)
            return TryFind(entity, parts[0], out var own)
                ? Resolve(own, $"row.{own.Name}", name ?? own.Name, permission)
                : Refuse($"'{entity.Name}' has no member '{parts[0]}'");

        if (!TryFind(entity, parts[0], out var reference))
            return Refuse($"'{entity.Name}' has no reference '{parts[0]}'");
        if (reference.IsCollection)
            return Refuse($"'{parts[0]}' is a collection, and a report reads one reference, not a collection");
        if (reference.Type is not INamedTypeSymbol { TypeKind: TypeKind.Class } target || target.SpecialType == SpecialType.System_String)
            return Refuse($"'{parts[0]}' is not a reference to an entity");
        if (target.AllInterfaces.Any(static i => i.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_IEnumerable_T))
            return Refuse($"'{parts[0]}' is a collection, and a report reads one reference, not a collection");
        if (PragmaticRegistration.IsLookup(target))
            return Refuse($"'{parts[0]}' is a [Lookup], read from the cache in memory and not from the database: report on its key, '{parts[0]}Id'");
        if (!TryFind(target, parts[1], out var member))
            return Refuse($"'{target.Name}' has no member '{parts[1]}'");
        return Resolve(member, $"row.{reference.Name}!.{member.Name}", name ?? reference.Name + member.Name, permission);
    }

    private static Resolved Resolve(Member member, string read, string name, string? permission)
    {
        if (member.Type is null)
            return Generated(member, read, name, permission);

        var type = member.Type;
        var nullable = false;
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } wrapped)
        {
            type = wrapped.TypeArguments[0];
            nullable = true;
        }

        var kind = KindOf(type);
        if (kind is null)
            return Unsupported(member.Type.ToDisplayString());
        var valueType = type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        return new Resolved(new ReportFieldModel(name, kind, read, valueType, nullable, permission), null);
    }

    /// <summary>A scalar member this generator adds, known by the type it is written with.</summary>
    private static Resolved Generated(Member member, string read, string name, string? permission)
    {
        var written = member.GeneratedType ?? "";
        var nullable = written.EndsWith("?", StringComparison.Ordinal);
        var bare = nullable ? written.Substring(0, written.Length - 1) : written;
        var (kind, valueType) = bare switch
        {
            "string" => ("Text", "string"),
            "bool" => ("Boolean", "bool"),
            "System.Guid" => ("Identifier", "global::System.Guid"),
            "System.DateTimeOffset" => ("Date", "global::System.DateTimeOffset"),
            "System.DateTime" => ("Date", "global::System.DateTime"),
            _ => ((string?)null, ""),
        };
        return kind is null
            ? Unsupported(written)
            : new Resolved(new ReportFieldModel(name, kind, read, valueType, nullable && kind != "Text", permission), null);
    }

    private static string? KindOf(ITypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Enum)
            return "Enum";
        switch (type.SpecialType)
        {
            case SpecialType.System_String:
                return "Text";
            case SpecialType.System_Byte or SpecialType.System_SByte or SpecialType.System_Int16 or SpecialType.System_UInt16
                or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64:
                return "Integer";
            case SpecialType.System_Decimal or SpecialType.System_Double or SpecialType.System_Single:
                return "Decimal";
            case SpecialType.System_Boolean:
                return "Boolean";
            case SpecialType.System_DateTime:
                return "Date";
        }

        return type.ToDisplayString() switch
        {
            "System.Guid" => "Identifier",
            "System.DateTimeOffset" or "System.DateOnly" => "Date",
            _ => null,
        };
    }

    /// <summary>
    ///     The member <paramref name="name" /> of <paramref name="type" />: written by hand, or one this generator adds. False when it has none,
    ///     which the caller reports as the member's refusal (PRAG0768).
    /// </summary>
    private static bool TryFind(INamedTypeSymbol type, string name, out Member member)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault(static p => !p.IsStatic && !p.IsIndexer) is { } found)
            {
                member = new Member(found.Name, found.Type, null, false);
                return true;
            }
        }

        foreach (var generated in TraitPropertyResolver.GetGeneratedProperties(type))
        {
            if (string.Equals(generated.Name, name, StringComparison.Ordinal))
            {
                member = new Member(generated.Name, generated.TypeSymbol, generated.TypeFullName, generated.IsCollection);
                return true;
            }
        }

        member = default;
        return false;
    }

    private static string? Named(AttributeData attribute, string name)
        => attribute.NamedArguments.FirstOrDefault(a => a.Key == name).Value.Value as string;

    private static Resolved Unsupported(string type)
        => Refuse($"its type '{type}' is not one a report reads: text, a number, a date, a boolean, a Guid or an enum");

    private static Resolved Refuse(string reason) => new(null, reason);

    /// <summary>A member: its symbol's type when it is written or a navigation; otherwise the type a generated scalar is written with.</summary>
    private readonly record struct Member(string Name, ITypeSymbol? Type, string? GeneratedType, bool IsCollection);

    private readonly record struct Resolved(ReportFieldModel? Field, string? Problem);
}
