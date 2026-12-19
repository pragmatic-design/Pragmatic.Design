namespace Pragmatic.Persistence.UserData;

/// <summary>
///     Keeps each user's profile data — saved grid layouts, favourites, the last filters used — in the database of the boundary that carries
///     it (<c>__UserData</c>), and generates the routes that list, read, save, rename, share and delete it under <c>/api/{boundary}/user-data</c>.
/// </summary>
/// <remarks>
///     <para>
///         A document is named, belongs to one user in one tenant, and has a kind (<c>grid-layout</c>, or one an application declares with
///         <see cref="UserDataAttribute" />) and an optional target, such as the grid it was saved from. Its payload is the kind's type, checked
///         when it is saved. One document per user, kind and target may be the default.
///     </para>
///     <para>
///         A document is shared read-only with a role or with the whole tenant by its owner, who needs <c>{boundary}.user-data.share</c> for it.
///         The default a user gets is their own, then one shared with a role they hold, then one shared with the tenant.
///     </para>
///     <para>
///         The table is mapped on EF Core, and on the Sql and documents engines through Pragmatic.Persistence.UserData.Engines.
///     </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class EnableUserDataAttribute : Attribute;
