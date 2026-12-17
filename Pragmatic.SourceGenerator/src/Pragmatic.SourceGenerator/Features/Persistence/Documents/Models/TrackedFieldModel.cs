namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Models;

/// <summary>One tracked field: the expression its snapshot keeps, the statement that writes it in a <c>$set</c>, and the member it is.</summary>
/// <param name="Value">The field's value as the snapshot keeps it, read from <c>e</c>: a scalar by value, a list or an embedded document by its BSON.</param>
/// <param name="Write">The statement that writes the field to a <c>BsonWriter w</c> from <c>e</c>.</param>
/// <param name="Member">The entity's property the field stores: what a save tells a changed member by.</param>
internal sealed record TrackedFieldModel(string Value, string Write, string Member);
