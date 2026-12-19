using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     The filter families of Pragmatic's entities in a plan: the slots in their numbering, the first parameter their values take, and the
///     <c>[VisibleBy]</c> dimensions whose ids the statements read (<c>{fv:k}</c>), by name.
/// </summary>
internal sealed record PlanFiltersModel(EquatableArray<FilterSlotModel> Slots, int FirstValue, EquatableArray<string> Dimensions);
