using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>What one declaration carrying <c>[Reportable]</c> contributes to its entity's catalog: the members it makes reportable, and its problems.</summary>
/// <param name="EntityFullName">The entity, with <c>global::</c>.</param>
/// <param name="EntityName">The entity's name: the source a query names.</param>
/// <param name="Fields">The members.</param>
/// <param name="Problems">What could not be made reportable.</param>
/// <param name="NamedEngine">The engine the entity's boundary names (<c>[PersistenceEngine]</c>); null when it names none.</param>
internal sealed record ReportableModel(
    string EntityFullName,
    string EntityName,
    EquatableArray<ReportFieldModel> Fields,
    EquatableArray<ReportProblem> Problems,
    string? NamedEngine);
