using System;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

internal static partial class SqlInterceptorGenerator
{
    internal sealed partial class Projection
    {
        /// <summary>
        ///     An aggregate over a collection as a correlated subquery: <c>[MapProperty("Lines.Count")]</c>, <c>[MapProperty("Lines.Sum(Quantity)")]</c>
        ///     (Sum, Min, Max of a child column), or by convention <c>LinesCount</c>. Null when the property is something else; a problem when it is an
        ///     aggregate the subset cannot write.
        /// </summary>
        private static string? TryAggregate(IPropertySymbol property, string? path, EntityModel entity, Func<INamedTypeSymbol, EntityModel?> entities, Compilation? compilation, out string? reader, out string? problem)
        {
            reader = null;
            problem = null;
            string collectionName, function, argument = "";
            if (path is not null)
            {
                var match = AggregatePath.Match(path);
                if (!match.Success || entity.Collection(match.Groups[1].Value) is null)
                    return null;
                collectionName = match.Groups[1].Value;
                function = match.Groups[2].Value;
                argument = match.Groups[3].Value;
            }
            else if (property.Name.EndsWith("Count", StringComparison.Ordinal) && property.Name.Length > "Count".Length && entity.Column(property.Name) is null && entity.Collection(property.Name.Substring(0, property.Name.Length - "Count".Length)) is not null)
            {
                collectionName = property.Name.Substring(0, property.Name.Length - "Count".Length);
                function = "Count";
            }
            else
            {
                return null;
            }

            var collection = entity.Collection(collectionName)!;
            var child = entities(collection.Child);
            if (child is null)
            {
                problem = $"{collection.Child.Name} is not an [Entity] the generator could read";
                return null;
            }

            var rules = child.Rules.Count == 0 ? null : ChildRules(child, entities, compilation, out problem);
            if (problem is not null)
                return null;

            if (collection.LinkProblem(entity, child) is { } linkProblem) // a composite key on either side: one column per key column
            {
                problem = linkProblem;
                return null;
            }

            var linkJoin = collection.LinkJoin(child, "c", "c_l"); // a many-to-many side: through its join table
            var predicate = collection.Matches(entity, "t", child, collection.IsLink ? "c_l" : "c"); // every key column of a composite parent
            if (child.RowPredicate is { } fixedPredicate)
                predicate += " AND " + fixedPredicate.Replace("t.\"", "c.\""); // a derived type's rows, a [SoftDelete] child's live ones (the fragment names the root alias)
            if (rules is not null)
                predicate += " AND " + rules; // the child's visibility rules: the rows the aggregate sees are the ones the child's reads see
            string value;
            if (function == "Count")
            {
                if (argument.Length > 0 || property.Type.SpecialType != SpecialType.System_Int32)
                {
                    problem = "a Count over a collection takes no column and fills an int";
                    return null;
                }

                value = "COUNT(*)";
                reader = "global::Pragmatic.Persistence.Sql.Planning.SqlValue.Count({r}, {i}, {d})";
            }
            else
            {
                var column = argument.Length > 0 ? child.Column(argument) : null;
                if (column is null || column.Owner is not null)
                {
                    problem = $"{function} over {collectionName} takes a column of {child.Type.Name} in parentheses: [MapProperty(\"{collectionName}.{function}(Quantity)\")]";
                    return null;
                }

                if (function != "Sum" && !EntityModel.IsNullable(property.Type))
                {
                    problem = $"{function} over an empty collection is NULL: make the property nullable ({EntityModel.Unwrap(property.Type).ToDisplayString()}?)";
                    return null;
                }

                if (function == "Average")
                {
                    var averaged = EntityModel.Unwrap(property.Type).SpecialType;
                    if (averaged is not (SpecialType.System_Double or SpecialType.System_Decimal))
                    {
                        problem = $"an Average over {collectionName} fills a double? or a decimal?";
                        return null;
                    }

                    // SQL Server's AVG over an integer column is an integer: a double's mean of one times 1E0 (a floating literal on SQL Server
                    // and MySQL, whose numeric mean would keep 4 more digits only), a decimal's times 1.0. A numeric column's mean is the
                    // dialect's (SQL Server: 6 digits past the point, truncated; MySQL: the column's plus div_precision_increment).
                    var factor = !EntityModel.IsInteger(column.Store) ? "" : averaged == SpecialType.System_Double ? " * 1E0" : " * 1.0";
                    value = $"AVG(c.\"{column.Column}\"{factor})";
                    var cast = averaged == SpecialType.System_Decimal ? "(decimal?)(decimal)" : "(double?)";
                    reader = $"({{r}}.IsDBNull({{i}}) ? null : {cast}global::Pragmatic.Persistence.Sql.Planning.SqlValue.Average({{r}}, {{i}}, {{d}}))";
                    return $"(SELECT {value} FROM \"{child.Table}\" c{(linkJoin is null ? "" : " " + linkJoin)} WHERE {predicate})";
                }

                value = function == "Sum" ? $"COALESCE(SUM(c.\"{column.Column}\"), 0)" : $"{function.ToUpperInvariant()}(c.\"{column.Column}\")";
                reader = EntityModel.ReaderFor(property.Type);
                if (reader is null)
                {
                    problem = $"type {property.Type.ToDisplayString()} is not read";
                    return null;
                }
            }

            return $"(SELECT {value} FROM \"{child.Table}\" c{(linkJoin is null ? "" : " " + linkJoin)} WHERE {predicate})";
        }
    }
}
