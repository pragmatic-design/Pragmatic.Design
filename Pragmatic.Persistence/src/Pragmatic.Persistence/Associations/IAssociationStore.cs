using System.Diagnostics.CodeAnalysis;
using Pragmatic.Specification;

namespace Pragmatic.Persistence.Associations;

/// <summary>
///     What <see cref="AssociationWriteJudge" /> reads through an engine: every read is the caller's, under its filters. The association's own reads
///     are its generated specifications (<see cref="AssociationRule" />), run here.
/// </summary>
/// <remarks>
///     A type read here carries the members an engine's set of it needs (EF Core's <c>Set&lt;T&gt;</c> and <c>Find</c>): the generated rule names
///     every type with <c>typeof</c>, so the requirement is met where the rule is written, not leaked.
/// </remarks>
public interface IAssociationStore
{
    /// <summary>The members an engine's typed set reads of an entity type.</summary>
    const DynamicallyAccessedMemberTypes EntityMembers = DynamicallyAccessedMemberTypes.PublicConstructors
                                                         | DynamicallyAccessedMemberTypes.NonPublicConstructors
                                                         | DynamicallyAccessedMemberTypes.PublicFields
                                                         | DynamicallyAccessedMemberTypes.NonPublicFields
                                                         | DynamicallyAccessedMemberTypes.PublicProperties
                                                         | DynamicallyAccessedMemberTypes.NonPublicProperties
                                                         | DynamicallyAccessedMemberTypes.Interfaces;

    /// <summary>The record of <paramref name="type" /> with <paramref name="key" />, or null when it is not there or the caller cannot see it.</summary>
    ValueTask<object?> FindRecordAsync([DynamicallyAccessedMembers(EntityMembers)] Type type, Guid key, CancellationToken ct);

    /// <summary>The rows of <typeparamref name="T" /> the specification matches.</summary>
    ValueTask<IReadOnlyList<T>> FindAsync<[DynamicallyAccessedMembers(EntityMembers)] T>(Specification<T> spec, CancellationToken ct) where T : class;

    /// <summary>Whether a row of <typeparamref name="T" /> matches the specification.</summary>
    ValueTask<bool> ExistsAsync<[DynamicallyAccessedMembers(EntityMembers)] T>(Specification<T> spec, CancellationToken ct) where T : class;
}
