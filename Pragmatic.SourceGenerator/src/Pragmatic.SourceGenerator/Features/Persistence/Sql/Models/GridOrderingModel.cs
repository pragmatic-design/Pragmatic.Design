using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     An engine's sort for a grid: its ordering and key types, and the compiled key of each sortable property and of the entity's key.
///     <paramref name="CustomFieldsColumn" />: the values column of a <c>[HasCustomFields]</c> entity on the Sql engine, whose keys the grid also
///     sorts and filters by (#1135); null elsewhere.
/// </summary>
internal sealed record GridOrderingModel(string Ordering, string Key, EquatableArray<OrderKeyModel> Keys, string? CustomFieldsColumn = null);
