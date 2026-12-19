using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Identity;
using Pragmatic.Result;
using Pragmatic.Result.Http;
using Pragmatic.Serialization;

namespace Pragmatic.Persistence.UserData;

/// <summary>
///     The profile data of the caller in <typeparamref name="TBoundary" />, an <see cref="EnableUserDataAttribute" /> boundary: what the
///     generated routes call, and what an endpoint asks for to apply a saved grid layout (<see cref="WithLayoutAsync" />).
/// </summary>
/// <remarks>
///     <para>
///         The caller sees their own documents and those shared with a role they hold or with their tenant, and changes only their own: a
///         document someone shared with them is refused as forbidden, one they cannot see is not found. A caller who is not signed in has no
///         profile data, and is refused as unauthorized.
///     </para>
///     <para>
///         Scoped: the boundary's store is (<see cref="IUserDataStore" />, keyed by the boundary), and so is the caller.
///     </para>
/// </remarks>
public sealed partial class UserData<TBoundary>(IServiceProvider services)
{
    private readonly IUserDataStore _store = services.GetRequiredKeyedService<IUserDataStore>(typeof(TBoundary));
    private readonly ICurrentUser? _caller = services.GetService<ICurrentUser>();
    private readonly TimeProvider _time = services.GetService<TimeProvider>() ?? TimeProvider.System;

    private JsonSerializerOptions Json => field ??= (services.GetService<PragmaticJsonOptions>() ?? PragmaticJsonOptions.Default).Build();

    /// <summary>The caller's documents of <paramref name="kind" /> for <paramref name="target" />, and those shared with them, by name.</summary>
    public async Task<Result<IReadOnlyList<UserDataEntry>, IError>> ListAsync(string kind, string? target, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<IReadOnlyList<UserDataEntry>, IError>.Failure(NotSignedIn());

        var records = await VisibleAsync(caller, kind, target, ct).ConfigureAwait(false);
        return Result<IReadOnlyList<UserDataEntry>, IError>.Success(
            [.. records.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Id).Select(r => Entry(caller, r))]);
    }

    /// <summary>The document <paramref name="id" />, when it is the caller's or shared with them.</summary>
    public async Task<Result<UserDataEntry, IError>> GetAsync(Guid id, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<UserDataEntry, IError>.Failure(NotSignedIn());

        var record = await FindVisibleAsync(caller, id, ct).ConfigureAwait(false);
        return record is null ? Result<UserDataEntry, IError>.Failure(NotFound(id)) : Result<UserDataEntry, IError>.Success(Entry(caller, record));
    }

    /// <summary>
    ///     The default of <paramref name="kind" /> for <paramref name="target" />: the caller's own, otherwise one shared with a role they hold,
    ///     otherwise one shared with their tenant, the latest changed first; not found when there is none.
    /// </summary>
    public async Task<Result<UserDataEntry, IError>> DefaultAsync(string kind, string? target, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<UserDataEntry, IError>.Failure(NotSignedIn());

        var defaults = (await VisibleAsync(caller, kind, target, ct).ConfigureAwait(false)).Where(r => r.IsDefault).ToList();
        var chosen = Latest(defaults.Where(r => r.OwnerId == caller.Id))
                     ?? Latest(defaults.Where(r => r.OwnerId != caller.Id && r.SharedWithRole.Length > 0 && caller.Roles.Contains(r.SharedWithRole)))
                     ?? Latest(defaults.Where(r => r.OwnerId != caller.Id && r.SharedWithTenant));
        return chosen is null
            ? Result<UserDataEntry, IError>.Failure(NotFound($"{kind}/{target}"))
            : Result<UserDataEntry, IError>.Success(Entry(caller, chosen));
    }

    private static UserDataRecord? Latest(IEnumerable<UserDataRecord> records) => records.OrderByDescending(r => r.UpdatedAt).FirstOrDefault();

    private async Task<List<UserDataRecord>> VisibleAsync(Caller caller, string kind, string? target, CancellationToken ct)
    {
        var records = await _store.ListAsync(caller.TenantId, kind, target ?? "", caller.Id, ct).ConfigureAwait(false);
        return [.. records.Where(r => Sees(caller, r))];
    }

    private async Task<UserDataRecord?> FindVisibleAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var record = await _store.FindAsync(id, ct).ConfigureAwait(false);
        return record is not null && Sees(caller, record) ? record : null;
    }

    /// <summary>Whether <paramref name="caller" /> may read <paramref name="record" />: theirs, or shared with them, in their tenant.</summary>
    private static bool Sees(Caller caller, UserDataRecord record)
        => record.TenantId == caller.TenantId
           && (record.OwnerId == caller.Id
               || record.SharedWithTenant
               || (record.SharedWithRole.Length > 0 && caller.Roles.Contains(record.SharedWithRole)));

    private static UserDataEntry Entry(Caller caller, UserDataRecord record)
    {
        using var payload = JsonDocument.Parse(record.Payload);
        return new UserDataEntry
        {
            Id = record.Id,
            Kind = record.Kind,
            Target = record.Target.Length == 0 ? null : record.Target,
            Name = record.Name,
            IsDefault = record.IsDefault,
            SharedWithRole = record.SharedWithRole.Length == 0 ? null : record.SharedWithRole,
            SharedWithTenant = record.SharedWithTenant,
            ReadOnly = record.OwnerId != caller.Id,
            Payload = payload.RootElement.Clone(),
            UpdatedAt = record.UpdatedAt,
        };
    }

    /// <summary>The caller, or null when nobody is signed in.</summary>
    private Caller? SignedIn()
        => _caller is { IsAuthenticated: true, Id.Length: > 0 } user
            ? new Caller(user.Id, user.TenantId ?? "", new HashSet<string>(user.Authorization.Roles, StringComparer.Ordinal))
            : null;

    private static UnauthorizedError NotSignedIn() => new() { Reason = "MissingToken" };

    private static NotFoundError NotFound(object id) => NotFoundError.For("UserData", id.ToString());

    private sealed record Caller(string Id, string TenantId, HashSet<string> Roles);
}
