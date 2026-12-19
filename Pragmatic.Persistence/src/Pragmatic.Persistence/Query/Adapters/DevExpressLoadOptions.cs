namespace Pragmatic.Persistence.Query.Adapters;

/// <summary>
///     DevExpress-compatible load options model.
/// </summary>
public sealed class DevExpressLoadOptions
{
    /// <summary>
    ///     The filter array in DevExpress format.
    /// </summary>
    public IReadOnlyList<object?>? Filter { get; init; }

    /// <summary>
    ///     The sort descriptors.
    /// </summary>
    public IReadOnlyList<DevExpressSortDescriptor>? Sort { get; init; }

    /// <summary>
    ///     The number of items to skip.
    /// </summary>
    public int? Skip { get; init; }

    /// <summary>
    ///     The number of items to take.
    /// </summary>
    public int? Take { get; init; }

    /// <summary>
    ///     Whether to require total count.
    /// </summary>
    public bool RequireTotalCount { get; init; }

    /// <summary>
    ///     Whether to require group count.
    /// </summary>
    public bool RequireGroupCount { get; init; }

    /// <summary>
    ///     A saved grid layout (<c>Pragmatic.Persistence.UserData.GridLayout</c>) whose filter and sort the request asks for, beside its own: an
    ///     endpoint applies it with <c>UserData&lt;TBoundary&gt;.WithLayoutAsync</c> before reading the page.
    /// </summary>
    public Guid? Layout { get; init; }
}
