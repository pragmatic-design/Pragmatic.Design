namespace Pragmatic.Persistence.Visibility;

/// <summary>How a <c>[VisibleBy]</c> rule applies to the caller.</summary>
public enum CallerVisibilityState
{
    /// <summary>The rule applies: the caller sees the rows of their own ids, and the rows with none.</summary>
    Active,

    /// <summary>The rule does not apply: the caller sees every row.</summary>
    Lifted,

    /// <summary>The caller sees no row: no one is authenticated, and the filters fail closed.</summary>
    Closed,
}
