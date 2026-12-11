using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>A <c>[Lookup]</c> whose Active member names no readable <c>bool</c> property of the row (PRAG0647).</summary>
/// <param name="TypeName">The lookup, as the diagnostic names it.</param>
/// <param name="Named">What <c>Active</c> names.</param>
/// <param name="Location">The lookup's declaration.</param>
internal sealed record LookupActiveProblem(string TypeName, string Named, LocationInfo? Location);
