using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;

/// <summary>
///     Diagnostics about the custom field values a query answers with (#1135). <c>PRAG0751</c>.
/// </summary>
internal static class QueryCustomFieldDiagnostics
{
    /// <summary>
    ///     The query's result carries the entity's custom field values in a member the generated read cannot replace.
    /// </summary>
    /// <remarks>
    ///     An error, because the alternative is a leak: the read keeps only the values the caller may read, and does so by putting a filtered
    ///     copy in the member. A member that cannot be set after construction would answer every value, the ones the caller may not read too.
    /// </remarks>
    public static readonly DiagnosticDescriptor CustomFieldsNotSettable = DiagnosticFactory.Error(
        "PRAG0751",
        "The custom fields of a query's result must be settable",
        "'{0}' answers '{1}', whose CustomFields member has no public setter: the read could not leave out the values the caller may not read — declare it {{ get; set; }}",
        "A query keeps only the custom field values the caller may read by setting a filtered copy on the result after the read.");
}
