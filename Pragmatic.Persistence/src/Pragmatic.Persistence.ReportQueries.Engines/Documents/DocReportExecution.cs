using Pragmatic.Persistence.Documents;
using Pragmatic.Persistence.Documents.Execution;
using Pragmatic.Persistence.Documents.Mongo.Bson;
using Pragmatic.Persistence.Documents.Planning;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     Runs a report plan on MongoDB: the plan written as the stages a generated grouped chain runs (<see cref="DocExecution.GroupListAsync{TEntity, TResult}" />),
///     so the session's rules (the tenant's documents, <c>[VisibleWhen]</c>, soft delete) join its <c>$match</c> as they join any chain's. The groups'
///     keys are <c>_id.k{i}</c>, a date's bucket the number the other engines answer (<c>yyyy</c>, <c>yyyymm</c>, <c>yyyymmdd</c>), the aggregates <c>a{j}</c>.
/// </summary>
public static class DocReportExecution
{
    /// <summary>The rows of <paramref name="plan" />, at most <paramref name="take" />.</summary>
    public static async Task<IReadOnlyList<ReportRow>> RunAsync<TEntity>(DocSession session, ReportPlan<TEntity> plan, int take, CancellationToken ct)
        where TEntity : class, IEntity, IDocumentEntity<TEntity>
    {
        Ensure.Ensure.ThrowIfNull(session);
        Ensure.Ensure.ThrowIfNull(plan);
        var conditions = plan.Filters.Select(static f => DocReportCondition.Of(f)
            ?? throw new NotSupportedException("A report filter the documents engine does not read reached a run: it is refused when the query is saved.")).ToList();
        var docPlan = new DocPlan<TEntity>(
            $"report query on {plan.Source.Name}",
            conditions.Count == 0 ? null : (w, _) => WriteConditions(w, conditions),
            sort: null,
            fields: null,
            group: w => WriteGroup(w, plan),
            groupRead: document => Read(document, plan),
            groupSort: w => WriteSort(w, plan));
        return await DocExecution.GroupListAsync(session.Query<ReportRow>().Take(take), docPlan, ct).ConfigureAwait(false);
    }

    private static void WriteConditions(BsonWriter w, List<DocReportCondition> conditions)
    {
        w.StartArray("$and");
        for (var i = 0; i < conditions.Count; i++)
        {
            w.StartDocument(i);
            conditions[i].Write(w);
            w.EndDocument();
        }

        w.EndArray();
    }

    private static void WriteGroup<TEntity>(BsonWriter w, ReportPlan<TEntity> plan)
    {
        if (plan.Groups.Count == 0)
        {
            w.WriteNull("_id");
        }
        else
        {
            w.StartDocument("_id");
            for (var i = 0; i < plan.Groups.Count; i++)
                WriteKey(w, $"k{i}", plan.Groups[i].Field.Path, plan.Groups[i].Bucket);
            w.EndDocument();
        }

        for (var j = 0; j < plan.Aggregates.Count; j++)
        {
            var aggregate = plan.Aggregates[j];
            w.StartDocument($"a{j}");
            if (aggregate.Field is null)
                w.Write("$sum", 1);
            else
                w.Write(aggregate.Function switch { "sum" => "$sum", "average" => "$avg", "min" => "$min", _ => "$max" }, "$" + aggregate.Field.Path);
            w.EndDocument();
        }
    }

    // A bucket is computed from $toDate, which reads a BSON datetime as it is and a DateOnly's "yyyy-MM-dd" text as that day, in UTC as the
    // other engines read a stored instant.
    private static void WriteKey(BsonWriter w, string name, string path, string? bucket)
    {
        if (bucket is null)
        {
            w.Write(name, "$" + path);
            return;
        }

        w.StartDocument(name);
        w.StartArray("$add");
        var parts = bucket switch
        {
            "year" => new[] { ("$year", 1L) },
            "month" => [("$year", 100L), ("$month", 1L)],
            _ => [("$year", 10000L), ("$month", 100L), ("$dayOfMonth", 1L)],
        };
        for (var i = 0; i < parts.Length; i++)
        {
            w.StartDocument(i);
            w.StartArray("$multiply");
            w.StartDocument(0);
            w.StartDocument(parts[i].Item1);
            w.Write("$toDate", "$" + path);
            w.EndDocument();
            w.EndDocument();
            w.Write(1, parts[i].Item2);
            w.EndArray();
            w.EndDocument();
        }

        w.EndArray();
        w.EndDocument();
    }

    // Take over groups needs an ordering on MongoDB (unordered groups come in the server's order): a query without one is ordered by its keys.
    private static void WriteSort<TEntity>(BsonWriter w, ReportPlan<TEntity> plan)
    {
        if (plan.Order.Count == 0)
        {
            w.Write("_id", 1);
            return;
        }

        foreach (var order in plan.Order)
            w.Write(order.Column < plan.Groups.Count ? $"_id.k{order.Column}" : $"a{order.Column - plan.Groups.Count}", order.Descending ? -1 : 1);
    }

    private static ReportRow Read<TEntity>(BsonDocument document, ReportPlan<TEntity> plan)
    {
        var row = new ReportRow();
        if (plan.Groups.Count > 0 && document.TryGetDocument("_id", out var key))
        {
            var keys = DocReportValues.Of(key);
            for (var i = 0; i < plan.Groups.Count; i++)
                row[i] = keys.GetValueOrDefault($"k{i}");
        }

        var values = DocReportValues.Of(document);
        for (var j = 0; j < plan.Aggregates.Count; j++)
            row[plan.Groups.Count + j] = values.GetValueOrDefault($"a{j}");
        return row;
    }
}
