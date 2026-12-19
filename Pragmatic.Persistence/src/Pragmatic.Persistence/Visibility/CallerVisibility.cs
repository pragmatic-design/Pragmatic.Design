using Pragmatic.Identity;
using Pragmatic.Persistence.Query.Filters;

namespace Pragmatic.Persistence.Visibility;

/// <summary>
///     What the caller of this scope sees of an entity declared <c>[VisibleBy&lt;TDimension&gt;]</c>: whether the rule applies to them, and
///     their ids of each dimension. Read by the generated query filters, once per query, as parameters.
/// </summary>
/// <remarks>
///     <para>
///         The rule is decided as the ownership and scope filters are (<c>IPermissionBasedFilter</c>), so a dimension, an owner and a scope
///         answer the same caller the same way: lifted in the elevated modes (<c>Admin</c>, <c>Background</c>, <c>Raw</c>), when every filter
///         is disabled or the entity's are (<c>[WithoutFilter&lt;TEntity&gt;]</c>); closed for a caller who is not authenticated when
///         <see cref="QueryFilterOptions.FailClosedWhenAnonymous" /> (the default), lifted for one otherwise; lifted while the caller's
///         permissions are being resolved, and for a caller holding the entity's <c>view-all</c> permission.
///     </para>
///     <para>
///         Scoped, like the services it reads: one per request or unit of work. The ids are resolved once per dimension in the scope.
///     </para>
/// </remarks>
public sealed class CallerVisibility(
    ICurrentUser? currentUser = null,
    IQueryFilterToggle? toggle = null,
    QueryFilterOptions? options = null,
    IVisibilityDimensionResolver? resolver = null,
    IEnumerable<IVisibilityDimensionSource>? sources = null)
{
    private readonly QueryFilterOptions _options = options ?? new QueryFilterOptions();
    private readonly IVisibilityDimensionResolver _resolver = resolver ?? new ClaimsVisibilityDimensionResolver();
    private readonly Dictionary<string, IVisibilityDimensionSource> _sources = (sources ?? []).ToDictionary(s => s.Name, StringComparer.Ordinal);
    private readonly Dictionary<Type, Array> _ids = [];

    /// <summary>
    ///     Whether the rule of <paramref name="entity" />, whose <c>view-all</c> permission is <paramref name="bypassPermission" />, applies to the
    ///     caller.
    /// </summary>
    public CallerVisibilityState StateOf(Type entity, string bypassPermission)
    {
        Ensure.Ensure.ThrowIfNull(entity);
        var mode = toggle?.CurrentMode ?? FilterMode.Normal;
        if (mode >= FilterMode.Admin || LiftedByCaller(entity))
            return CallerVisibilityState.Lifted;
        if (currentUser is not { IsAuthenticated: true })
            return _options.FailClosedWhenAnonymous ? CallerVisibilityState.Closed : CallerVisibilityState.Lifted;
        if (currentUser.Authorization.IsResolvingPermissions)
            return CallerVisibilityState.Lifted;
        return currentUser.Authorization.HasPermission(bypassPermission) ? CallerVisibilityState.Lifted : CallerVisibilityState.Active;
    }

    /// <summary>True when the caller sees every row of <paramref name="entity" />: the rule does not apply to them.</summary>
    public bool Lifts(Type entity, string bypassPermission) => StateOf(entity, bypassPermission) == CallerVisibilityState.Lifted;

    /// <summary>True when the caller sees no row of <paramref name="entity" /> at all.</summary>
    public bool Closes(Type entity, string bypassPermission) => StateOf(entity, bypassPermission) == CallerVisibilityState.Closed;

    /// <summary>The caller's ids of <typeparamref name="TDimension" />; empty without an authenticated caller.</summary>
    public TKey[] Of<TDimension, TKey>()
        where TDimension : IVisibilityDimension<TKey>
        where TKey : IParsable<TKey>
    {
        if (currentUser is not { IsAuthenticated: true })
            return [];
        if (_ids.TryGetValue(typeof(TDimension), out var known))
            return (TKey[])known;

        var ids = _resolver.Resolve<TDimension, TKey>(currentUser);
        _ids[typeof(TDimension)] = ids;
        return ids;
    }

    /// <summary>The caller's ids of the dimension named <paramref name="dimension" /> (its full type name), as an array of its key type.</summary>
    /// <exception cref="InvalidOperationException">No source names the dimension: the generated registration was not called.</exception>
    public Array Ids(string dimension)
    {
        Ensure.Ensure.ThrowIfNull(dimension);
        if (!_sources.TryGetValue(dimension, out var source))
            throw new InvalidOperationException(
                $"No visibility dimension source is registered for '{dimension}'. The generated query filter registration registers one for each "
                + "dimension an entity declares with [VisibleBy]; call it in the host.");
        return source.Ids(this);
    }

    /// <summary>The caller's half: every filter disabled, or the entity's (<c>[WithoutFilter&lt;TEntity&gt;]</c>).</summary>
    private bool LiftedByCaller(Type entity)
        => toggle is not null && (toggle.AllDisabled || toggle.GetDisabledFilterTypes().Contains(entity));
}
