using Pragmatic.Identity;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Result;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The catalog of <typeparamref name="TEntity" />'s reportable members, as the generator writes it: the source a report query names, the
///     check of a definition against it (<see cref="Plan" />), and the dispatch of a plan to an engine with the entity's type known.
/// </summary>
public sealed class ReportSource<TEntity> : IReportSource
    where TEntity : class, IEntity
{
    private readonly Dictionary<string, ReportField<TEntity>> _byName;

    /// <summary>The catalog of <typeparamref name="TEntity" />, published under <paramref name="name" />.</summary>
    public ReportSource(string name, IReadOnlyList<ReportField<TEntity>> fields)
    {
        Ensure.Ensure.ThrowIfNullOrWhiteSpace(name);
        Ensure.Ensure.ThrowIfNull(fields);
        Name = name;
        TypedFields = fields;
        _byName = new Dictionary<string, ReportField<TEntity>>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
            _byName.Add(field.Name, field);
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public Type EntityType => typeof(TEntity);

    /// <summary>The members, with their typed reads.</summary>
    public IReadOnlyList<ReportField<TEntity>> TypedFields { get; }

    /// <inheritdoc />
    public IReadOnlyList<ReportField> Fields => TypedFields;

    /// <inheritdoc />
    public Task<IReadOnlyList<ReportRow>> RunAsync(IReportRunner runner, ReportPlan plan, int take, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(runner);
        if (plan is not ReportPlan<TEntity> typed || !ReferenceEquals(plan.Source, this))
            throw new ArgumentException($"The plan was not resolved by the report source '{Name}'.", nameof(plan));
        return runner.RunAsync(typed, take, ct);
    }

    /// <inheritdoc />
    public string? Refusal(IReportRunner runner, ReportPlan plan)
    {
        Ensure.Ensure.ThrowIfNull(runner);
        if (plan is not ReportPlan<TEntity> typed || !ReferenceEquals(plan.Source, this))
            throw new ArgumentException($"The plan was not resolved by the report source '{Name}'.", nameof(plan));
        return runner.Refusal(typed);
    }

    /// <inheritdoc />
    public Result<ReportPlan, IError> Plan(ReportQueryDefinition definition, ICurrentUser? caller)
    {
        Ensure.Ensure.ThrowIfNull(definition);
        return new ReportPlanner<TEntity>(this, definition, caller).Build();
    }

    /// <summary>The member named <paramref name="name" />, or null.</summary>
    internal ReportField<TEntity>? Field(string? name) => name is not null && _byName.TryGetValue(name, out var field) ? field : null;
}
