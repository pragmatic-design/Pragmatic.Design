namespace Pragmatic.Persistence.Visibility;

/// <summary>
///     A dimension a row belongs to and a caller works in: an organization, a site, a department. An entity names it with
///     <c>[VisibleBy&lt;TDimension&gt;(nameof(Column))]</c>, and a caller sees the rows whose value is among theirs.
/// </summary>
/// <typeparam name="TKey">The type of the dimension's ids, which is the type of the column that holds one.</typeparam>
/// <remarks>
///     A dimension is declared once and named by every entity that belongs to it, so the rule is written once. Its members are static: the
///     generated code reads <see cref="ClaimType" /> off the type, with nothing to construct.
/// </remarks>
/// <example>
///     <code>
/// public sealed class Site : IVisibilityDimension&lt;Guid&gt;
/// {
///     public static string ClaimType =&gt; "site";
/// }
///     </code>
/// </example>
public interface IVisibilityDimension<TKey>
    where TKey : IParsable<TKey>
{
    /// <summary>
    ///     The claim the default resolver (<see cref="ClaimsVisibilityDimensionResolver" />) reads the caller's ids from, one claim per id.
    /// </summary>
    static abstract string ClaimType { get; }
}
