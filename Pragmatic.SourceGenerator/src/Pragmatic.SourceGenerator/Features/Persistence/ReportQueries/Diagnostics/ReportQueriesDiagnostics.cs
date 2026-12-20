using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Diagnostics;

/// <summary>Diagnostics about report queries (#1145): a <c>[Reportable]</c> member (<c>PRAG0768</c>), an <c>[EnableReportQueries]</c> boundary (<c>PRAG0769</c>).</summary>
internal static class ReportQueriesDiagnostics
{
    /// <summary>
    ///     A <c>[Reportable]</c> the catalog cannot offer: not on an entity, a type a report does not read, a path that is not one reference and
    ///     a member, a collection, or a name another member of the entity already has. An error: a query naming the member would be refused at
    ///     save while the attribute says it is offered.
    /// </summary>
    public static readonly DiagnosticDescriptor CannotReport = DiagnosticFactory.Error(
        "PRAG0768",
        "A member cannot be offered to report queries",
        "[Reportable] '{0}': {1}",
        "A report reads text, numbers, dates, booleans, Guids and enums of an entity, or of an entity one reference away (Reference.Member on the " +
        "entity class). A collection is not a reference: report on the entity the collection holds instead.");

    /// <summary>
    ///     <c>[EnableReportQueries]</c> on a class that is not a <c>[Boundary]</c>, or on a boundary the Sql or documents engine persists without
    ///     Pragmatic.Persistence.ReportQueries.Engines referenced. A warning: in the first case nothing is generated, in the second every call
    ///     fails at run time, since no store is registered for the boundary.
    /// </summary>
    public static readonly DiagnosticDescriptor CannotApply = DiagnosticFactory.Warning(
        "PRAG0769",
        "Report queries cannot apply",
        "[EnableReportQueries] on '{0}': {1}",
        "Put [EnableReportQueries] on the [Boundary] class. A boundary on the Sql or documents engine needs " +
        "Pragmatic.Persistence.ReportQueries.Engines referenced by its module, which registers the store and the runner over the boundary's session.");
}
