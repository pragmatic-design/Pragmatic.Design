using System.Collections.Immutable;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     Model for generating OnModelCreating inheritance mapping configuration.
/// </summary>
internal sealed record InheritanceMappingModel
{
    public required string Namespace { get; init; }
    public required string BaseTypeName { get; init; }
    public required string BaseFullTypeName { get; init; }
    public required string Strategy { get; init; }
    public string DiscriminatorColumn { get; init; } = "Discriminator";

    /// <summary>
    ///     Whether <c>[Inheritance(DiscriminatorColumn = …)]</c> names the column. A declared name is kept under a naming convention, as
    ///     <c>[Column]</c> is; EF Core's default <c>Discriminator</c> is renamed with the other derived columns.
    /// </summary>
    public bool DiscriminatorColumnDeclared { get; init; }

    /// <summary>Concrete derived types in the hierarchy.</summary>
    public EquatableArray<DerivedTypeModel> DerivedTypes { get; init; } = EquatableArray<DerivedTypeModel>.Empty;

    public bool IsValid => !string.IsNullOrEmpty(BaseTypeName) && !string.IsNullOrEmpty(Strategy);
    public bool HasDerivedTypes => !DerivedTypes.IsDefaultOrEmpty;
}

internal sealed record DerivedTypeModel
{
    public required string TypeName { get; init; }
    public required string FullTypeName { get; init; }
    public string? DiscriminatorValue { get; init; }

    /// <summary>The table a TPT or TPC hierarchy stores this type in: its <c>[Table]</c>, otherwise its name pluralised.</summary>
    public required string TableName { get; init; }

    /// <summary>
    ///     The same table under <c>PragmaticNamingConvention=SnakeCase</c>: a derived name in snake_case, a declared one as written. Both
    ///     are read here, where the symbol is, and the template picks one with the compilation's convention.
    /// </summary>
    public required string SnakeCaseTableName { get; init; }

    /// <summary>The schema its <c>[Table]</c> names, or null for the database's default.</summary>
    public string? TableSchema { get; init; }
}
