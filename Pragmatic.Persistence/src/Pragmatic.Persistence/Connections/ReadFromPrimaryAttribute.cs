namespace Pragmatic.Persistence.Connections;

/// <summary>
///     On a <c>[Query]</c> or a read endpoint: it reads the primary although its database declares a read connection
///     (<c>[PragmaticDatabase(ReadConfigKey = …)]</c>), so it sees a write the moment the write is committed. For a read whose answer must not
///     lag: a balance checked before a payment, a status a workflow branches on.
/// </summary>
/// <remarks>
///     A caller's reads right after their own write go to the primary without it (<see cref="ReadYourWritesOptions.Window" />): this is for a
///     read that must be current whoever wrote last.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ReadFromPrimaryAttribute : Attribute;
