using Pragmatic.Persistence.Entity;

namespace PragmaticEntities.Tests;

/// <summary>
///     A harbour, known by its code: the key a <see cref="Mooring" /> holds instead of its id (#1174). Soft deleted, so its code is unique for
///     every row and not only the live ones: a foreign key refers to it.
/// </summary>
[Entity]
[SoftDelete]
public partial class Harbour : IEntity
{
    [LogicKey]
    public string Code { get; set; } = "";

    public string Name { get; set; } = "";
}
