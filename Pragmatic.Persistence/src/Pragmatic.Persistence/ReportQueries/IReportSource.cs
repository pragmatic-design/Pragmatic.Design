using Pragmatic.Identity;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Result;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     An entity report queries may read, and its reportable members: the catalog the generator writes for every entity with a
///     <see cref="ReportableAttribute" /> member, published in <see cref="ReportSources" />.
/// </summary>
public interface IReportSource
{
    /// <summary>The name a query names the entity by.</summary>
    string Name { get; }

    /// <summary>The entity.</summary>
    Type EntityType { get; }

    /// <summary>The members, by name.</summary>
    IReadOnlyList<ReportField> Fields { get; }

    /// <summary>Checks <paramref name="definition" /> against the members and what <paramref name="caller" /> may read, and resolves it.</summary>
    Result<ReportPlan, IError> Plan(ReportQueryDefinition definition, ICurrentUser? caller);

    /// <summary>Runs <paramref name="plan" />, which this source resolved, on <paramref name="runner" />.</summary>
    Task<IReadOnlyList<ReportRow>> RunAsync(IReportRunner runner, ReportPlan plan, int take, CancellationToken ct);

    /// <summary>Why <paramref name="runner" /> cannot run <paramref name="plan" />, which this source resolved; null when it can.</summary>
    string? Refusal(IReportRunner runner, ReportPlan plan);
}
