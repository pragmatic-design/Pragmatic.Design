using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     An engine's sort for a grid: its ordering and key types, and the compiled key of each sortable property and of the entity's key.
///     <paramref name="CustomFieldsColumn" />: the values column (the values field on the documents engine) of a <c>[HasCustomFields]</c> entity,
///     whose keys the grid also sorts and filters by (#1135, #1149); null elsewhere. <paramref name="JsonKeyFactory" />: the method that builds the
///     key of one read of that column, <c>(column, JsonKeyKind)</c>; null for the key type's own <c>OnJsonKey</c>.
/// </summary>
internal sealed record GridOrderingModel(string Ordering, string Key, EquatableArray<OrderKeyModel> Keys, string? CustomFieldsColumn = null, string? JsonKeyFactory = null);
