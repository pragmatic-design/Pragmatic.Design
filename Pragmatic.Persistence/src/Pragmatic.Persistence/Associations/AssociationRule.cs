namespace Pragmatic.Persistence.Associations;

/// <summary>An association entity and the pairs it declares, as the generated module start registers it (<see cref="AssociationRules" />).</summary>
/// <param name="AssociationType">The association entity.</param>
/// <param name="Pairs">The pairs it may link.</param>
/// <param name="LinksOf">
///     The links whose given side is the record of the given name and key, read through the store with the entity's generated specification.
/// </param>
/// <param name="Overlaps">
///     Whether another link of the same records and role overlaps the given link's period, read the same way; null when a link has no period.
/// </param>
public sealed record AssociationRule(
    Type AssociationType,
    IReadOnlyList<AssociationPair> Pairs,
    Func<IAssociationStore, AssociationSide, string, Guid, CancellationToken, ValueTask<IReadOnlyList<IAssociation>>> LinksOf,
    Func<IAssociationStore, IAssociation, CancellationToken, ValueTask<bool>>? Overlaps)
{
    /// <summary>The declared pair of the two names, or null when the entity does not link them.</summary>
    public AssociationPair? PairOf(string parentName, string childName)
    {
        foreach (var pair in Pairs)
        {
            if (string.Equals(pair.ParentName, parentName, StringComparison.Ordinal) && string.Equals(pair.ChildName, childName, StringComparison.Ordinal))
                return pair;
        }

        return null;
    }
}
