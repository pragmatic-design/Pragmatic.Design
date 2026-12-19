namespace Pragmatic.Persistence.Visibility;

/// <summary>
///     A dimension known by name: what an engine that names it in its statements (the Sql and document engines read a dimension by its full type
///     name) asks for the caller's ids. The generator registers one per dimension an entity declares, typed, so the name reaches the ids without a
///     lookup by reflection.
/// </summary>
public interface IVisibilityDimensionSource
{
    /// <summary>The dimension's full type name, as the generated statements name it.</summary>
    string Name { get; }

    /// <summary>The caller's ids of the dimension, as an array of its key type.</summary>
    Array Ids(CallerVisibility caller);
}
