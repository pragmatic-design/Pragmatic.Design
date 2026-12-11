namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>
///     The lookup a foreign key points to, fully qualified, and the <c>bool</c> member of its rows that says whether one may still be
///     chosen: what a write of that key checks.
/// </summary>
internal sealed record LookupActiveCheck(string LookupFullTypeName, string ActiveMember);
