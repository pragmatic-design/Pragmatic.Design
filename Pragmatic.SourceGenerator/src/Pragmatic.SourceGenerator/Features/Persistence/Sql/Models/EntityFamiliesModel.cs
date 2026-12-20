using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;

/// <summary>
///     A Pragmatic entity's filter families on the runtime path (<c>SqlEntityFamilies</c>): the slots, numbered as the entity marks them
///     (<c>{f:k}</c>…<c>{/f:k}</c>); the marked predicates per dialect where the entity is the root, and where it is a to-one navigation's target
///     (its live rows and its tenancy, under <c>t</c> for the runtime to put under the join's alias), the caller's values still tokens
///     (<c>{ft}</c>, <c>{fu}</c>, <c>{fs}</c>, <c>{fn}</c>) for the runtime to number after the statement's own; the slot of each of the entity's
///     rules, in their order; the <c>[VisibleBy]</c> dimensions the text reads (<c>{fv:k}</c>), by name.
/// </summary>
internal sealed record EntityFamiliesModel(
    EquatableArray<FilterSlotModel> Slots,
    DialectTextsModel Root,
    DialectTextsModel Target,
    EquatableArray<int> RuleSlots,
    EquatableArray<string> Dimensions);
