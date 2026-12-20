using System.Linq.Expressions;
using Pragmatic.Identity;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Expressions;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Checks a definition against <typeparamref name="TEntity" />'s catalog and the caller's permissions, and resolves it to a plan. Every
///     problem is reported at once, in one refusal: a query is checked when it is saved, so an administrator sees what to fix before anyone runs it.
/// </summary>
internal sealed class ReportPlanner<TEntity>(ReportSource<TEntity> source, ReportQueryDefinition definition, ICurrentUser? caller)
    where TEntity : class, IEntity
{
    /// <summary>The most aggregates a query computes.</summary>
    private const int MaxAggregates = ReportRow.Columns - ReportKey.Parts;

    private readonly List<string> _problems = [];
    private readonly List<ReportColumn> _columns = [];
    private readonly List<ReportField?> _columnFields = [];

    public Result<ReportPlan, IError> Build()
    {
        var filters = Filters();
        var groups = Groups();
        var aggregates = Aggregates();
        if (groups.Count == 0 && aggregates.Count == 0)
            _problems.Add("a query groups by a member or computes an aggregate");
        var order = Order();
        if (definition.Limit is <= 0)
            _problems.Add("the limit is a positive number");

        if (_problems.Count > 0)
            return Result<ReportPlan, IError>.Failure(new BadRequestError
            {
                Field = "definition",
                Reason = $"The query cannot be saved: {string.Join("; ", _problems)}.",
            });
        return Result<ReportPlan, IError>.Success(
            new ReportPlan<TEntity>(source, _columns, _columnFields, definition.Limit, filters, groups, aggregates, order));
    }

    private List<Expression<Func<TEntity, bool>>> Filters()
    {
        var filters = new List<Expression<Func<TEntity, bool>>>();
        for (var i = 0; i < definition.Filters.Count; i++)
        {
            var filter = definition.Filters[i];
            if (Readable(filter.Field, $"filters[{i}]") is not { } field)
                continue;
            var comparison = field.Filter(filter.Operator, filter.Value);
            if (comparison.Predicate is { } predicate)
                filters.Add(predicate);
            else
                _problems.Add($"filters[{i}] on '{field.Name}': {comparison.Refusal}");
        }

        return filters;
    }

    private List<ReportGroupPart<TEntity>> Groups()
    {
        var groups = new List<ReportGroupPart<TEntity>>();
        if (definition.GroupBy.Count > ReportKey.Parts)
            _problems.Add($"a query groups by at most {ReportKey.Parts} members");
        for (var i = 0; i < definition.GroupBy.Count && i < ReportKey.Parts; i++)
        {
            var group = definition.GroupBy[i];
            if (Readable(group.Field, $"groupBy[{i}]") is not { } field)
                continue;
            var bucket = group.Bucket?.Trim().ToLowerInvariant();
            LambdaExpression? read;
            char slot;
            if (field.Kind == ReportFieldKind.Date)
            {
                (read, slot) = (bucket switch { "year" => field.Year, "month" => field.Month, "day" => field.Day, _ => null }, 'L');
                if (read is null)
                {
                    _problems.Add($"groupBy[{i}]: the date '{field.Name}' is grouped by a bucket, year, month or day");
                    continue;
                }
            }
            else if (bucket is not null)
            {
                _problems.Add($"groupBy[{i}]: '{field.Name}' is not a date, so it has no bucket");
                continue;
            }
            else
            {
                (read, slot) = (field.Key, SlotOf(field.Kind));
                if (read is null)
                {
                    _problems.Add($"groupBy[{i}]: '{field.Name}' cannot be grouped by");
                    continue;
                }
            }

            var name = string.IsNullOrWhiteSpace(group.Name) ? bucket is null ? field.Name : $"{field.Name}_{bucket}" : group.Name.Trim();
            if (AddColumn(name, bucket is null ? TypeOf(field.Kind) : "integer", bucket is null ? field : null, $"groupBy[{i}]"))
                groups.Add(new ReportGroupPart<TEntity>(field, bucket, read, slot));
        }

        return groups;
    }

    private List<ReportAggregatePart<TEntity>> Aggregates()
    {
        var aggregates = new List<ReportAggregatePart<TEntity>>();
        if (definition.Aggregates.Count > MaxAggregates)
            _problems.Add($"a query computes at most {MaxAggregates} aggregates");
        for (var i = 0; i < definition.Aggregates.Count && i < MaxAggregates; i++)
        {
            var aggregate = definition.Aggregates[i];
            var function = (aggregate.Function ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(aggregate.Alias))
            {
                _problems.Add($"aggregates[{i}] needs an alias, the name of its column");
                continue;
            }

            if (function == "count")
            {
                if (!string.IsNullOrEmpty(aggregate.Field))
                    _problems.Add($"aggregates[{i}]: a count counts rows, and names no member");
                else if (AddColumn(aggregate.Alias.Trim(), "integer", null, $"aggregates[{i}]"))
                    aggregates.Add(new ReportAggregatePart<TEntity>("count", null, null));
                continue;
            }

            if (function is not ("sum" or "average" or "min" or "max"))
            {
                _problems.Add($"aggregates[{i}]: the function '{aggregate.Function}' is not count, sum, average, min or max");
                continue;
            }

            if (Readable(aggregate.Field, $"aggregates[{i}]") is not { } field)
                continue;
            var value = function switch { "sum" => field.Sum, "average" => field.Average, "min" => field.Min, _ => field.Max };
            if (value is null)
            {
                _problems.Add($"aggregates[{i}]: '{field.Name}' has no {function}");
                continue;
            }

            var type = function switch
            {
                "average" => "decimal",
                "sum" => field.Kind == ReportFieldKind.Integer ? "integer" : "decimal",
                _ => TypeOf(field.Kind),
            };
            if (AddColumn(aggregate.Alias.Trim(), type, field.Kind == ReportFieldKind.Enum ? field : null, $"aggregates[{i}]"))
                aggregates.Add(new ReportAggregatePart<TEntity>(function, field, value));
        }

        return aggregates;
    }

    private List<ReportOrderPart> Order()
    {
        var order = new List<ReportOrderPart>();
        for (var i = 0; i < definition.OrderBy.Count; i++)
        {
            var index = _columns.FindIndex(c => string.Equals(c.Name, definition.OrderBy[i].Column, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                _problems.Add($"orderBy[{i}]: the result has no column '{definition.OrderBy[i].Column}'");
            else
                order.Add(new ReportOrderPart(index, definition.OrderBy[i].Descending));
        }

        return order;
    }

    /// <summary>The member, when the catalog has it and the caller may read it; otherwise the problem is recorded.</summary>
    private ReportField<TEntity>? Readable(string? name, string where)
    {
        if (source.Field(name) is not { } field)
        {
            _problems.Add($"{where}: '{name}' is not a reportable member of {source.Name}");
            return null;
        }

        if (field.ReadPermission is { } permission && caller?.Authorization.HasPermission(permission) != true)
        {
            _problems.Add($"{where}: you may not read '{field.Name}'");
            return null;
        }

        return field;
    }

    private bool AddColumn(string name, string type, ReportField? field, string where)
    {
        if (_columns.Exists(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            _problems.Add($"{where}: the result already has a column '{name}'");
            return false;
        }

        _columns.Add(new ReportColumn(name, type));
        _columnFields.Add(field);
        return true;
    }

    private static char SlotOf(ReportFieldKind kind) => kind switch
    {
        ReportFieldKind.Text => 'T',
        ReportFieldKind.Decimal => 'D',
        ReportFieldKind.Boolean => 'B',
        ReportFieldKind.Identifier => 'G',
        _ => 'L',
    };

    private static string TypeOf(ReportFieldKind kind) => kind switch
    {
        ReportFieldKind.Text or ReportFieldKind.Enum => "text",
        ReportFieldKind.Integer => "integer",
        ReportFieldKind.Decimal => "decimal",
        ReportFieldKind.Date => "date",
        ReportFieldKind.Boolean => "boolean",
        _ => "guid",
    };
}
