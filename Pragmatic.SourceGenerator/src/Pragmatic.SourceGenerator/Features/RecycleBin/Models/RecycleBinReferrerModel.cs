namespace Pragmatic.SourceGenerator.Features.RecycleBin.Models;

/// <summary>An entity of the same boundary that holds a key to a type of the bin, which the purge must not delete from under it.</summary>
internal sealed record RecycleBinReferrerModel
{
    /// <summary>The entity holding the key, fully qualified with <c>global::</c>.</summary>
    public required string FullTypeName { get; init; }

    /// <summary>Its key to the bin's type (e.g. "PropertyId").</summary>
    public required string ForeignKeyPropertyName { get; init; }

    /// <summary>The member of the bin's type the key holds: <c>PersistenceId</c>, or its logic key.</summary>
    public required string KeyMember { get; init; }

    /// <summary>
    ///     Whether the referrer is soft-deletable itself: then a row of it the same purge deletes does not hold the parent back, and
    ///     its filter is the one to lift to see it.
    /// </summary>
    public required bool IsSoftDelete { get; init; }
}
