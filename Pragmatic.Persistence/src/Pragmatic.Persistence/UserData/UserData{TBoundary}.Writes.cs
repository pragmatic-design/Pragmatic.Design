using System.Text.Json;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.UserData;

/// <summary>The writes: only to the caller's own documents.</summary>
public sealed partial class UserData<TBoundary>
{
    /// <summary>
    ///     Saves a new document of <paramref name="kind" /> for <paramref name="target" />, named <paramref name="name" />; as the caller's default
    ///     when <paramref name="isDefault" />, in place of the one before. The payload must read as the kind's type.
    /// </summary>
    public async Task<Result<UserDataEntry, IError>> SaveAsync(
        string kind, string? target, string name, JsonElement payload, bool isDefault, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<UserDataEntry, IError>.Failure(NotSignedIn());
        if (Invalid(kind, target, name) is { } invalid)
            return Result<UserDataEntry, IError>.Failure(invalid);

        var normalized = UserDataKinds.Normalize(kind, payload, Json);
        if (normalized.IsFailure)
            return Result<UserDataEntry, IError>.Failure(normalized.Error);

        var now = _time.GetUtcNow();
        var record = new UserDataRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = caller.TenantId,
            OwnerId = caller.Id,
            Kind = kind,
            Target = target ?? "",
            Name = name.Trim(),
            IsDefault = isDefault,
            Payload = normalized.Value,
            CreatedAt = now,
            UpdatedAt = now,
        };

        if (isDefault)
            await ClearDefaultAsync(caller, record, ct).ConfigureAwait(false);
        await _store.InsertAsync(record, ct).ConfigureAwait(false);
        return Result<UserDataEntry, IError>.Success(Entry(caller, record));
    }

    /// <summary>
    ///     Changes the caller's document <paramref name="id" />: what is given, and nothing else. Marking it the default unmarks the caller's
    ///     previous one of its kind and target.
    /// </summary>
    public async Task<Result<UserDataEntry, IError>> UpdateAsync(
        Guid id, string? name, JsonElement? payload, bool? isDefault, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<UserDataEntry, IError>.Failure(NotSignedIn());

        var owned = await OwnedAsync(caller, id, ct).ConfigureAwait(false);
        if (owned.IsFailure)
            return Result<UserDataEntry, IError>.Failure(owned.Error);

        var record = owned.Value;
        if (name is not null)
        {
            if (Invalid(record.Kind, record.Target, name) is { } invalid)
                return Result<UserDataEntry, IError>.Failure(invalid);
            record.Name = name.Trim();
        }

        if (payload is { } given)
        {
            var normalized = UserDataKinds.Normalize(record.Kind, given, Json);
            if (normalized.IsFailure)
                return Result<UserDataEntry, IError>.Failure(normalized.Error);
            record.Payload = normalized.Value;
        }

        if (isDefault is { } makeDefault)
        {
            if (makeDefault && !record.IsDefault)
                await ClearDefaultAsync(caller, record, ct).ConfigureAwait(false);
            record.IsDefault = makeDefault;
        }

        record.UpdatedAt = _time.GetUtcNow();
        await _store.UpdateAsync(record, ct).ConfigureAwait(false);
        return Result<UserDataEntry, IError>.Success(Entry(caller, record));
    }

    /// <summary>
    ///     Shares the caller's document <paramref name="id" /> read-only with <paramref name="role" /> or with the whole tenant, or neither, which
    ///     takes it back. The route that calls it is behind <c>{boundary}.user-data.share</c>.
    /// </summary>
    public async Task<Result<UserDataEntry, IError>> ShareAsync(Guid id, string? role, bool tenant, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<UserDataEntry, IError>.Failure(NotSignedIn());
        if (role is { Length: > UserDataRecord.MaxKeyLength })
            return Result<UserDataEntry, IError>.Failure(TooLong("role", UserDataRecord.MaxKeyLength));

        var owned = await OwnedAsync(caller, id, ct).ConfigureAwait(false);
        if (owned.IsFailure)
            return Result<UserDataEntry, IError>.Failure(owned.Error);

        var record = owned.Value;
        record.SharedWithRole = role?.Trim() ?? "";
        record.SharedWithTenant = tenant;
        record.UpdatedAt = _time.GetUtcNow();
        await _store.UpdateAsync(record, ct).ConfigureAwait(false);
        return Result<UserDataEntry, IError>.Success(Entry(caller, record));
    }

    /// <summary>Deletes the caller's document <paramref name="id" />.</summary>
    public async Task<VoidResult<IError>> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return VoidResult<IError>.Failure(NotSignedIn());

        var owned = await OwnedAsync(caller, id, ct).ConfigureAwait(false);
        if (owned.IsFailure)
            return VoidResult<IError>.Failure(owned.Error);

        await _store.DeleteAsync(owned.Value, ct).ConfigureAwait(false);
        return VoidResult<IError>.Success();
    }

    /// <summary>
    ///     The caller's own document <paramref name="id" />. One shared with them is forbidden: they can read it and not change it. One they
    ///     cannot see is not found, as if it did not exist.
    /// </summary>
    private async Task<Result<UserDataRecord, IError>> OwnedAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var record = await FindVisibleAsync(caller, id, ct).ConfigureAwait(false);
        if (record is null)
            return Result<UserDataRecord, IError>.Failure(NotFound(id));
        return record.OwnerId == caller.Id
            ? Result<UserDataRecord, IError>.Success(record)
            : Result<UserDataRecord, IError>.Failure(ForbiddenError.ActionDenied("change", "a document shared with you, which is read-only"));
    }

    /// <summary>Unmarks the caller's default of <paramref name="record" />'s kind and target, other than the record itself.</summary>
    private async Task ClearDefaultAsync(Caller caller, UserDataRecord record, CancellationToken ct)
    {
        var all = await _store.ListAsync(caller.TenantId, record.Kind, record.Target, caller.Id, ct).ConfigureAwait(false);
        foreach (var previous in all.Where(r => r.OwnerId == caller.Id && r.IsDefault && r.Id != record.Id))
        {
            previous.IsDefault = false;
            await _store.UpdateAsync(previous, ct).ConfigureAwait(false);
        }
    }

    private static BadRequestError? Invalid(string kind, string? target, string name)
    {
        if (string.IsNullOrWhiteSpace(kind))
            return new BadRequestError { Field = "kind", Reason = "A document needs a kind." };
        if (kind.Length > UserDataRecord.MaxKeyLength)
            return TooLong("kind", UserDataRecord.MaxKeyLength);
        if (target is { Length: > UserDataRecord.MaxKeyLength })
            return TooLong("target", UserDataRecord.MaxKeyLength);
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestError { Field = "name", Reason = "A document needs a name." };
        return name.Trim().Length > UserDataRecord.MaxNameLength ? TooLong("name", UserDataRecord.MaxNameLength) : null;
    }

    private static BadRequestError TooLong(string field, int max) => new() { Field = field, Reason = $"The {field} is longer than {max} characters." };
}
