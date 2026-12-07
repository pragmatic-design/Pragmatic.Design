namespace Pragmatic.Persistence.Sql.Shapes;

/// <summary>
///     One column a shaped plan exposes to the client: its name (the row type's member), the kind its values convert to, and whether it is a
///     JSON column (<c>SqlJson</c>, <c>SqlJsonDocument</c>): a client may then address a key in it as <c>Column.key</c>.
/// </summary>
public sealed record SqlShapeColumn(string Name, SqlParamKind Kind, bool IsJson = false);
