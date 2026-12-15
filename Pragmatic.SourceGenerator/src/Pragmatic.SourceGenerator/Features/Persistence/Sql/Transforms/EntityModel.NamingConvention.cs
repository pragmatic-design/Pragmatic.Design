using Microsoft.CodeAnalysis;
using Pragmatic.Contracts;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The solution's naming convention (<c>PragmaticNamingConvention</c>) on the Sql engine's names: under snake_case every name the generator
///     derives (a table from the pluralized type, a column from the property, a join table, the discriminator) is written as EF Core's model and
///     the schema write it, so the three read and write the same columns. A declared name (<c>[Table]</c>, <c>[Column]</c>, a relation's join
///     table, an inheritance's discriminator column) is kept as written.
/// </summary>
internal sealed partial class EntityModel
{
    /// <summary>True when the entity was read under the snake_case convention: the names derived from it (foreign keys, indexes) follow it.</summary>
    public bool SnakeCase { get; set; } // set, not init: the generator compiles for netstandard2.0

    /// <summary>A name the generator derives, under the convention <paramref name="snakeCase" /> says.</summary>
    internal static string ConventionName(string name, bool snakeCase) => snakeCase ? SnakeCaseNames.Of(name) : name;

    /// <summary>
    ///     Whether the convention names <paramref name="type" />'s table: a type is named by the convention of the assembly that declares it. One
    ///     of this compilation follows the project's; one of a referenced module, the convention its persistence metadata records, which PRAG0656
    ///     holds equal to the host's. A package's row (an outbox, a job, a saga, the audit trail, an imported package's entity) was compiled
    ///     without the property, records none, and keeps the name its package gives it, on every engine, as the convention promises.
    /// </summary>
    internal static bool ConventionApplies(INamedTypeSymbol type, bool snakeCase)
        => snakeCase && (type.DeclaringSyntaxReferences.Length > 0 || NamingConventionCheck.RecordsSnakeCase(type.ContainingAssembly));
}
