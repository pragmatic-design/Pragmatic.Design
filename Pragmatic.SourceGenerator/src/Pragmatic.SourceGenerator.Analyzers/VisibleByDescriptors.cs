using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Analyzers;

/// <summary>
///     Descriptors for <c>[VisibleBy&lt;TDimension&gt;(property)]</c>, <c>PRAG0764</c>–<c>PRAG0766</c>.
/// </summary>
/// <remarks>
///     Each is an error because the generator would otherwise leave the dimension out, and a rule that is left out is every row shown to
///     every caller.
/// </remarks>
internal static class VisibleByDescriptors
{
    private const string Category = "Pragmatic.Persistence";

    /// <summary>PRAG0764: the type named is not a dimension.</summary>
    public static readonly DiagnosticDescriptor NotADimension = new(
        "PRAG0764",
        "VisibleBy names a type that is not a visibility dimension",
        "'{0}' declares [VisibleBy<{1}>], but {1} does not implement IVisibilityDimension<TKey>. A dimension states the type of its ids "
        + "and the claim they come from.",
        Category,
        DiagnosticSeverity.Error,
        true,
        "Implement IVisibilityDimension<TKey> on the dimension, with the type of its ids and a static ClaimType.");

    /// <summary>PRAG0765: the column named is not a property of the entity.</summary>
    public static readonly DiagnosticDescriptor NoSuchProperty = new(
        "PRAG0765",
        "VisibleBy names a property the entity does not have",
        "'{0}' declares [VisibleBy<{1}>(\"{2}\")], and {0} has no property {2}. Name the column holding the row's id of the dimension, "
        + "with nameof.",
        Category,
        DiagnosticSeverity.Error,
        true,
        "The rule compares that column with the caller's ids, so it has to exist on the entity.");

    /// <summary>PRAG0766: the column's type is not the dimension's key.</summary>
    public static readonly DiagnosticDescriptor WrongPropertyType = new(
        "PRAG0766",
        "VisibleBy column is not of the dimension's key type",
        "'{0}' declares [VisibleBy<{1}>({2})], but {2} is {3} and the ids of {1} are {4}. The column has to be of the dimension's key "
        + "type, or its nullable for a row that may belong to none.",
        Category,
        DiagnosticSeverity.Error,
        true,
        "The caller's ids are bound to the query as one parameter of the dimension's key type and compared with the column.");
}
