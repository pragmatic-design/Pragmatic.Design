using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Transforms;

/// <summary>
///     Reads an <c>[Importable&lt;TCreate&gt;]</c> or <c>[Importable&lt;TCreate, TUpdate&gt;(Key = …)]</c> declaration (#1142): the members of each
///     mutation a cell can fill, typed at compile time, so the generated import assigns them by name and never looks one up at run time. What
///     the declaration gets wrong travels in the model's problems, each a <c>PRAG0762</c>.
/// </summary>
internal static class ImportTransform
{
    public const string CreateOnly = "Pragmatic.Persistence.Entity.ImportableAttribute`1";
    public const string CreateAndUpdate = "Pragmatic.Persistence.Entity.ImportableAttribute`2";

    public static ImportModel? Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        // The attribute is on a class (the syntax predicate) and is the one this transform was registered for: both are given.
        var entity = (INamedTypeSymbol)context.TargetSymbol;
        var attribute = context.Attributes[0];
        var attributeClass = attribute.AttributeClass!;

        var problems = new List<string>();
        var where = LocationInfo.From(attribute.ApplicationSyntaxReference?.GetSyntax(ct).GetLocation());
        var create = Mutation(attributeClass.TypeArguments[0], entity, problems, update: false);
        var update = attributeClass.TypeArguments.Length > 1 ? Mutation(attributeClass.TypeArguments[1], entity, problems, update: true) : null;
        var keyName = Named(attribute, "Key") as string;

        ImportMemberModel? key = null;
        if (update is not null)
        {
            var property = keyName is null ? null : ImportMembers.Properties(entity, settable: false).FirstOrDefault(p => p.Name == keyName);
            key = property is null ? null : ImportMembers.Of(property, isRequired: true);
            if (key is null)
                problems.Add($"its Key '{keyName}' is not a member of '{entity.Name}' that holds one value a cell can be read as");
            else if (!create.Members.Any(m => m.Name == key.Name))
                problems.Add($"its Key '{keyName}' is not a member of '{attributeClass.TypeArguments[0].Name}', so no column carries it");
        }

        return new ImportModel(
            entity.ToDisplayString(),
            create,
            update,
            key,
            Named(attribute, "Formats") as int? ?? 7,
            Named(attribute, "MaxRows") as int? ?? 100_000,
            Math.Max(1, Named(attribute, "BatchSize") as int? ?? 100),
            Named(attribute, "JobAboveRows") as int? ?? 0,
            where,
            problems.ToImmutableArray());
    }

    public static object? Named(AttributeData attribute, string name)
        => attribute.NamedArguments.FirstOrDefault(a => a.Key == name).Value.Value;

    private static ImportMutationModel Mutation(ITypeSymbol type, INamedTypeSymbol entity, List<string> problems, bool update)
    {
        if (!IsMutationOf(type, entity))
            problems.Add($"'{type.Name}' is not a Mutation<{entity.Name}>");

        // The member an update loads its record by, as the mutation's own transform finds it; absent, the generator adds an Id.
        var idMember = update
            ? type.GetMembers().OfType<IPropertySymbol>().FirstOrDefault(p => !p.IsStatic && p.Name is "Id" or "PersistenceId")?.Name ?? "Id"
            : null;
        var members = new List<ImportMemberModel>();
        foreach (var property in ImportMembers.Properties(type, settable: true))
        {
            if (property.Name == idMember)
                continue;
            if (ImportMembers.Of(property, property.IsRequired) is { } member)
                members.Add(member);
            else if (property.IsRequired)
                problems.Add($"'{type.Name}.{property.Name}' is required and of a type no cell can be read as ({property.Type.ToDisplayString()})");
        }

        return new ImportMutationModel(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), members.ToImmutableArray(), idMember);
    }

    private static bool IsMutationOf(ITypeSymbol type, INamedTypeSymbol entity)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current is { Name: "Mutation", TypeArguments.Length: 1 } && SymbolEqualityComparer.Default.Equals(current.TypeArguments[0], entity))
                return true;
        }

        return false;
    }
}
