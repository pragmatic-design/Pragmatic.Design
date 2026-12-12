using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>A <c>[Lookup]</c> whose Label member names no readable <c>string</c> or <c>LocalizedString</c> property of the row (PRAG0653).</summary>
/// <param name="TypeName">The lookup, as the diagnostic names it.</param>
/// <param name="Named">What <c>Label</c> names.</param>
/// <param name="Location">The lookup's declaration.</param>
internal sealed record LookupLabelProblem(string TypeName, string Named, LocationInfo? Location);
