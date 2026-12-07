namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>A member a <c>ShapeAsync</c> client may name, with the kind of its values, and whether it is a JSON column a client may address a key in.</summary>
internal sealed record ShapeColumnModel(string Name, string Kind, bool IsJson);
