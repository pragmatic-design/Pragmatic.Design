namespace Pragmatic.Persistence.Associations;

/// <summary>
///     Marks the property of an association entity that holds the link's role (<see cref="AssociatesAttribute{TParent, TChild}" />): two links of
///     the same records in different roles do not overlap each other. One per entity.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class AssociationRoleAttribute : Attribute;
