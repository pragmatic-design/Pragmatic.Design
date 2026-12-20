using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

/// <summary>An entity's catalog: every member its declarations made reportable, by name.</summary>
/// <param name="EntityFullName">The entity, with <c>global::</c>.</param>
/// <param name="EntityName">The name a query names it by.</param>
/// <param name="Fields">The members.</param>
/// <param name="NamedEngine">The engine the entity's boundary names; null when it names none.</param>
internal sealed record ReportSourceModel(string EntityFullName, string EntityName, EquatableArray<ReportFieldModel> Fields, string? NamedEngine);
