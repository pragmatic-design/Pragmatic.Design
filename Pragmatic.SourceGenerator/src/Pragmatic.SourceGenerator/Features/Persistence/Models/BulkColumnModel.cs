namespace Pragmatic.SourceGenerator.Features.Persistence.Models;

/// <summary>
///     One column of the bulk descriptor a repository hands <c>BulkExecutor</c>: the EF Core property it writes, its role, and the C#
///     that reads its value from the entity.
/// </summary>
/// <param name="Path">
///     The property in EF Core's model: its name, or <c>{ValueObject}.{Member}</c> for a column of a complex property.
/// </param>
/// <param name="Role">The <c>BulkColumnRole</c> member, by name.</param>
/// <param name="Read">The expression that reads the value from <c>entity</c>.</param>
internal sealed record BulkColumnModel(string Path, string Role, string Read);
