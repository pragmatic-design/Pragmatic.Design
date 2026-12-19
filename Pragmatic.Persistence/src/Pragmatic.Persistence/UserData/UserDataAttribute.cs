namespace Pragmatic.Persistence.UserData;

/// <summary>
///     Declares a type as the payload of a kind of user profile data (<see cref="EnableUserDataAttribute" />): a document of
///     <paramref name="kind" /> is saved only when its payload reads as this type, and is stored as this type writes it.
/// </summary>
/// <remarks>
///     The generator registers the type with <see cref="UserDataKinds" /> when the assembly loads, and the payload is read and written through
///     the application's JSON options (<c>PragmaticJsonOptions</c>), with no reflection of its own: register the type in a
///     <c>[JsonSerializable]</c> context for a Native AOT publish. <c>grid-layout</c> is the framework's (<see cref="GridLayout" />).
/// </remarks>
/// <param name="kind">The kind's name, as a route carries it: lowercase, words joined by a hyphen.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class UserDataAttribute(string kind) : Attribute
{
    /// <summary>The kind's name.</summary>
    public string Kind { get; } = kind;
}
