using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     The table an entity is stored in: the name its <c>[Table]</c> declares, otherwise its type name pluralised.
/// </summary>
/// <remarks>
///     ⚠️ One rule, read by everything that names the table: the migration schema, the keys that point at the table, the EF Core
///     configuration and the inheritance mapping. The schema read <c>[Table]</c> and EF Core did not, so the migrator created one table
///     and every query asked for another: a clean build, a host that started, and 42P01 on the first read.
/// </remarks>
internal static class EntityTableName
{
    private const string TableAttributeName = "System.ComponentModel.DataAnnotations.Schema.TableAttribute";

    /// <summary>The table of an entity already read into its model.</summary>
    public static string Of(EntityMetadataModel entity) => entity.CustomTableName ?? StringHelper.Pluralize(entity.TypeName);

    /// <summary>
    ///     The table of an entity under the project's naming convention: a derived name in snake_case when <paramref name="snakeCase" />
    ///     (<c>OrderLine</c> → <c>order_lines</c>, pluralised first), a declared one as written.
    /// </summary>
    public static string Of(EntityMetadataModel entity, bool snakeCase)
        => entity.CustomTableName ?? Derived(entity.TypeName, snakeCase);

    /// <summary>The table of <paramref name="type" />, and the schema its <c>[Table]</c> names, if any.</summary>
    public static (string Name, string? Schema) Of(INamedTypeSymbol type, bool snakeCase = false)
    {
        var (name, schema) = Declared(type);
        return (name ?? Derived(type.Name, snakeCase), schema);
    }

    private static string Derived(string typeName, bool snakeCase)
    {
        var plural = StringHelper.Pluralize(typeName);
        return snakeCase ? Pragmatic.Contracts.SnakeCaseNames.Of(plural) : plural;
    }

    /// <summary>
    ///     What <c>[Table("name", Schema = "schema")]</c> on <paramref name="type" /> declares: both null without the attribute.
    /// </summary>
    public static (string? Name, string? Schema) Declared(INamedTypeSymbol type)
    {
        var attr = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == TableAttributeName);
        if (attr is null)
            return (null, null);

        var name = attr.ConstructorArguments.Length > 0 ? attr.ConstructorArguments[0].Value as string : null;

        string? schema = null;
        foreach (var named in attr.NamedArguments)
        {
            if (named.Key == "Schema")
            {
                schema = named.Value.Value as string;
                break;
            }
        }

        return (name, schema);
    }
}
