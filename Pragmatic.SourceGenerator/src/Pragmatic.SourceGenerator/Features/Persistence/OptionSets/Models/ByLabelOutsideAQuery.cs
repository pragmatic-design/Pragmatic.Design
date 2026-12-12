using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>A <c>[Filter(ByLabel = true)]</c> or <c>[Sort(ByLabel = true)]</c> on a type that is not a <c>[Query]</c> (PRAG0655).</summary>
/// <param name="Attribute">Filter or Sort.</param>
/// <param name="TypeName">The type that declares the property.</param>
/// <param name="PropertyName">The property.</param>
/// <param name="Location">The property's declaration.</param>
internal sealed record ByLabelOutsideAQuery(string Attribute, string TypeName, string PropertyName, LocationInfo? Location);
