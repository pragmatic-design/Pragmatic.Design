namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     On a <c>string</c> property of a DTO mapped from an entity: the label, in the caller's language, of the option the entity's
///     <paramref name="member" /> holds. The key stays where it is; this is the text a user reads beside it.
/// </summary>
/// <remarks>
///     The member is an enum marked <see cref="OptionSetAttribute" />. The label follows the request's culture and its fallback chain,
///     as a <c>LocalizedString</c> read as a <c>string</c> does; an option no translation file names reads as its key.
/// </remarks>
/// <param name="member">The option member of the source entity, by name.</param>
/// <example>
///     <code>
///     public DispatchState State { get; init; }
///
///     [OptionLabel("State")]
///     public string? StateLabel { get; init; }
///     </code>
/// </example>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class OptionLabelAttribute(string member) : Attribute
{
    /// <summary>The option member of the source entity whose label this property carries.</summary>
    public string Member { get; } = member;
}
