namespace Pragmatic.Persistence.Entity;

/// <summary>
///     Imports the entity from a file, creating the rows whose <see cref="Key" /> matches no record with <typeparamref name="TCreate" /> and
///     changing the ones that match with <typeparamref name="TUpdate" />.
/// </summary>
/// <typeparam name="TCreate">The mutation that creates one record from one row.</typeparam>
/// <typeparam name="TUpdate">The mutation that changes the record a row's key names.</typeparam>
/// <remarks>
///     The record is found through the entity's repository, inside the caller's filters: a key that names a record the caller cannot see
///     creates a new one, as a create through the API would.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ImportableAttribute<TCreate, TUpdate> : ImportableAttribute<TCreate>
{
    /// <summary>The entity's member a row is matched on, by name (<c>nameof(Amenity.Name)</c>); the file must carry it as a column.</summary>
    public required string Key { get; set; }
}
