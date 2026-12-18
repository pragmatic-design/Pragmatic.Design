using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.DisplayNames;

namespace Pragmatic.Persistence.EFCore.DisplayNames;

/// <summary>
///     A boundary's database on EF Core, for the display name recompute and triggers: its context's raw SQL, so its connection, transaction,
///     logging and command interceptors are the save's.
/// </summary>
/// <param name="context">The boundary's context.</param>
public sealed class EfDisplayNameDatabase(DbContext context) : IDisplayNameDatabase
{
    /// <inheritdoc />
    public string? Dialect => EfDisplayNameSql.DialectOf(context.Database.ProviderName);

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        => context.Database.ExecuteSqlRawAsync(EfDisplayNameSql.Raw(sql), Values(values), ct);

    /// <inheritdoc />
    public async Task<Guid?> KeyAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        => await context.Database.SqlQueryRaw<Guid?>(EfDisplayNameSql.Raw(sql), Values(values)).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    // EF Core takes a null parameter as an untyped DBNull, which a provider may refuse to compare: none of these statements binds one.
    private static object[] Values(IReadOnlyList<object?> values)
    {
        Ensure.Ensure.ThrowIfNull(values);
        var bound = new object[values.Count];
        for (var i = 0; i < bound.Length; i++)
            bound[i] = values[i] ?? throw new ArgumentException($"Parameter @p{i} is null: a display name statement binds no null.", nameof(values));
        return bound;
    }
}
