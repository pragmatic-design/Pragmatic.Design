namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     On an entity: the member that classifies a record, as <c>[ClassifiedBy(nameof(CategoryId))]</c>. The category stays an entity of the
///     application; the framework only uses the member's value to choose its own per-category configuration, such as the pattern of
///     <see cref="HasDisplayNameAttribute" />.
/// </summary>
/// <param name="member">The classifying member: a string, a number or a <see cref="Guid" />, nullable or not.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ClassifiedByAttribute(string member) : Attribute
{
    /// <summary>The classifying member's name.</summary>
    public string Member { get; } = member;
}
