namespace Pragmatic.Persistence.UserData.Engines;

/// <summary>
///     The fields of <c>__UserData</c> the Sql engine's row and the documents engine's document share, so one mapping serves both
///     (<see cref="UserDataFields" />). The instants are UTC ticks, as EF Core's configuration stores them.
/// </summary>
public interface IUserDataFields
{
    Guid Id { get; set; }

    string TenantId { get; set; }

    string OwnerId { get; set; }

    string Kind { get; set; }

    string Target { get; set; }

    string Name { get; set; }

    bool IsDefault { get; set; }

    string SharedWithRole { get; set; }

    bool SharedWithTenant { get; set; }

    string Payload { get; set; }

    long CreatedAt { get; set; }

    long UpdatedAt { get; set; }
}
