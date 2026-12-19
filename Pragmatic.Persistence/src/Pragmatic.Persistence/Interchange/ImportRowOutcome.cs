namespace Pragmatic.Persistence.Interchange;

/// <summary>What an import did, or in a dry run would do, with one row.</summary>
public enum ImportRowOutcome
{
    /// <summary>A new record was created from the row.</summary>
    Created,

    /// <summary>The record the row's key names was changed.</summary>
    Updated,

    /// <summary>The row was not written; <see cref="ImportRowResult.Problems" /> says why.</summary>
    Refused,
}
