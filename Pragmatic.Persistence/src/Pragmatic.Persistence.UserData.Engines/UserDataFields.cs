namespace Pragmatic.Persistence.UserData.Engines;

/// <summary>A document between <see cref="UserDataRecord" /> and an engine's row or document.</summary>
internal static class UserDataFields
{
    /// <summary><paramref name="target" /> with <paramref name="record" />'s fields.</summary>
    public static T From<T>(T target, UserDataRecord record) where T : IUserDataFields
    {
        target.Id = record.Id;
        target.TenantId = record.TenantId;
        target.OwnerId = record.OwnerId;
        target.Kind = record.Kind;
        target.Target = record.Target;
        target.Name = record.Name;
        target.IsDefault = record.IsDefault;
        target.SharedWithRole = record.SharedWithRole;
        target.SharedWithTenant = record.SharedWithTenant;
        target.Payload = record.Payload;
        target.CreatedAt = record.CreatedAt.UtcTicks;
        target.UpdatedAt = record.UpdatedAt.UtcTicks;
        return target;
    }

    /// <summary>The record <paramref name="source" /> holds.</summary>
    public static UserDataRecord ToRecord(IUserDataFields source) => new()
    {
        Id = source.Id,
        TenantId = source.TenantId,
        OwnerId = source.OwnerId,
        Kind = source.Kind,
        Target = source.Target,
        Name = source.Name,
        IsDefault = source.IsDefault,
        SharedWithRole = source.SharedWithRole,
        SharedWithTenant = source.SharedWithTenant,
        Payload = source.Payload,
        CreatedAt = new DateTimeOffset(source.CreatedAt, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(source.UpdatedAt, TimeSpan.Zero),
    };
}
