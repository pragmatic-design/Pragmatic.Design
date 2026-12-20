using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.ReportQueries;

public sealed partial class ReportQueries<TBoundary>
{
    /// <summary>Saves a new query of the caller's tenant as a draft, checked against its entity's catalog.</summary>
    public async Task<Result<ReportQueryEntry, IError>> SaveAsync(string name, JsonElement definition, CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<ReportQueryEntry, IError>.Failure(NotSignedIn());
        if (InvalidName(name) is { } invalid)
            return Result<ReportQueryEntry, IError>.Failure(invalid);
        var checkedDefinition = Check(definition);
        if (!checkedDefinition.IsSuccess)
            return Result<ReportQueryEntry, IError>.Failure(checkedDefinition.Error);

        var now = _time.GetUtcNow();
        var record = new ReportQueryRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = caller.TenantId,
            Name = name.Trim(),
            Source = checkedDefinition.Value.Source,
            Draft = Write(checkedDefinition.Value),
            CreatedBy = caller.Id,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await _store.InsertAsync(record, ct).ConfigureAwait(false);
        return Result<ReportQueryEntry, IError>.Success(Entry(record));
    }

    /// <summary>Changes a query's name or draft; what was published stays as it was until the next publication.</summary>
    public async Task<Result<ReportQueryEntry, IError>> UpdateAsync(Guid id, string? name, JsonElement? definition, CancellationToken ct = default)
    {
        var found = await FindAsync(id, ct).ConfigureAwait(false);
        if (!found.IsSuccess)
            return Result<ReportQueryEntry, IError>.Failure(found.Error);
        var record = found.Value;

        if (name is not null)
        {
            if (InvalidName(name) is { } invalid)
                return Result<ReportQueryEntry, IError>.Failure(invalid);
            record.Name = name.Trim();
        }

        if (definition is { } changed)
        {
            var checkedDefinition = Check(changed);
            if (!checkedDefinition.IsSuccess)
                return Result<ReportQueryEntry, IError>.Failure(checkedDefinition.Error);
            record.Source = checkedDefinition.Value.Source;
            record.Draft = Write(checkedDefinition.Value);
        }

        record.UpdatedAt = _time.GetUtcNow();
        await _store.UpdateAsync(record, ct).ConfigureAwait(false);
        return Result<ReportQueryEntry, IError>.Success(Entry(record));
    }

    /// <summary>
    ///     Publishes the draft: checked again (the caller's permissions, the catalog), it becomes what a run reads, and its result's columns are
    ///     fixed until the next publication.
    /// </summary>
    public async Task<Result<ReportQueryEntry, IError>> PublishAsync(Guid id, CancellationToken ct = default)
    {
        var found = await FindAsync(id, ct).ConfigureAwait(false);
        if (!found.IsSuccess)
            return Result<ReportQueryEntry, IError>.Failure(found.Error);
        var record = found.Value;

        var definition = JsonSerializer.Deserialize(record.Draft, ReportQueriesJsonContext.Default.ReportQueryDefinition)!;
        var plan = PlanOf(definition);
        if (!plan.IsSuccess)
            return Result<ReportQueryEntry, IError>.Failure(plan.Error);

        record.Published = record.Draft;
        record.PublishedColumns = JsonSerializer.Serialize([.. plan.Value.Columns], ReportQueriesJsonContext.Default.ListReportColumn);
        record.PublishedAt = _time.GetUtcNow();
        await _store.UpdateAsync(record, ct).ConfigureAwait(false);
        return Result<ReportQueryEntry, IError>.Success(Entry(record));
    }

    /// <summary>The definition, read and checked; the refusal names every problem.</summary>
    private Result<ReportQueryDefinition, IError> Check(JsonElement json)
    {
        ReportQueryDefinition? definition;
        try
        {
            definition = json.ValueKind == JsonValueKind.Object ? json.Deserialize(ReportQueriesJsonContext.Default.ReportQueryDefinition) : null;
        }
        catch (JsonException e)
        {
            return Result<ReportQueryDefinition, IError>.Failure(new BadRequestError { Field = "definition", Reason = $"The definition is not a report query: {e.Message}" });
        }

        if (definition is null)
            return Result<ReportQueryDefinition, IError>.Failure(new BadRequestError { Field = "definition", Reason = "The definition is a JSON object." });
        // A list sent as null, or left out, has been seen to arrive as null in the Showcase host though the property defaults to empty
        // (INVESTIGATE: the same call outside the host keeps the default). Either way it means no entries.
        definition = definition with
        {
            Filters = definition.Filters ?? [],
            GroupBy = definition.GroupBy ?? [],
            Aggregates = definition.Aggregates ?? [],
            OrderBy = definition.OrderBy ?? [],
        };
        var plan = PlanOf(definition);
        if (!plan.IsSuccess)
            return Result<ReportQueryDefinition, IError>.Failure(plan.Error);
        // A definition the boundary's engine cannot run is refused here, naming what it does not read, not at every run after.
        var runner = services.GetRequiredKeyedService<IReportRunner>(typeof(TBoundary));
        if (plan.Value.Source.Refusal(runner, plan.Value) is { } refusal)
            return Result<ReportQueryDefinition, IError>.Failure(new BadRequestError { Field = "definition", Reason = refusal });
        return Result<ReportQueryDefinition, IError>.Success(definition with { Source = plan.Value.Source.Name });
    }

    /// <summary>The definition resolved against its entity's catalog, for the caller.</summary>
    private Result<ReportPlan, IError> PlanOf(ReportQueryDefinition definition)
        => ReportSources.Find(definition.Source) is { } source
            ? source.Plan(definition, _caller)
            : Result<ReportPlan, IError>.Failure(new BadRequestError { Field = "source", Reason = $"'{definition.Source}' is not an entity report queries may read." });

    private static string Write(ReportQueryDefinition definition) => JsonSerializer.Serialize(definition, ReportQueriesJsonContext.Default.ReportQueryDefinition);

    private static BadRequestError? InvalidName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return new BadRequestError { Field = "name", Reason = "A query needs a name." };
        return name.Trim().Length > ReportQueryRecord.MaxNameLength
            ? new BadRequestError { Field = "name", Reason = $"The name is longer than {ReportQueryRecord.MaxNameLength} characters." }
            : null;
    }
}
