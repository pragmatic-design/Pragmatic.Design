using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Pragmatic.Persistence.Sql;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Models;
using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The Select written on an <c>IQueryable&lt;T&gt;</c> of an entity, run by the runtime path. Its lambda is read here as the compile-time
///     chain reads it, and the interceptor hands that very lambda to the runtime with the columns and the reader written for it
///     (<c>SqlProjectionMap.Seen</c>): an anonymous type or a DTO without [MapFrom] is then read with no reflection. The call still runs
///     System.Linq's Select; the runtime path finds the projection when the lambda reaches its tree.
/// </summary>
internal static partial class SqlInterceptorGenerator
{
    private static bool EmitSeenSelect(List<InterceptorModel> interceptors, List<SeenProjectionModel> seen, CallSite call, Func<INamedTypeSymbol, EntityModel?> entities, int index)
    {
        // Queryable.Select<TSource, TResult>(IQueryable<TSource>, Expression<Func<TSource, TResult>>): not the overload with the index. Called as an
        // extension (source.Select(…)) the symbol is the reduced method, whose parameters start after the receiver.
        var parameters = call.Method.Parameters;
        if (call.Name != "Select" || call.Method.ContainingType.ToDisplayString() != "System.Linq.Queryable" || call.Method.TypeArguments.Length != 2
            || parameters.Length != (call.Method.ReducedFrom is null ? 2 : 1) || parameters[parameters.Length - 1].Type is not INamedTypeSymbol { TypeArguments.Length: 1 } expression
            || expression.TypeArguments[0] is not INamedTypeSymbol { TypeArguments.Length: 2 })
            return false;
        if (call.Invocation.ArgumentList.Arguments.Count != 1 || call.Invocation.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax { ExpressionBody: not null } lambda)
            return false; // a selector held in a variable: the lambda is not here to read
        if (call.Method.TypeArguments[0] is INamedTypeSymbol { Name: "IGrouping", TypeArguments.Length: 2 } grouping)
            return EmitSeenGroupSelect(interceptors, seen, call, entities, index, lambda, grouping);
        if (!SymbolEqualityComparer.Default.Equals(call.Method.TypeArguments[0], call.Entity) || entities(call.Entity) is not { IsRawShape: false } entity)
            return false;
        if (!TryParameter(call.Model, lambda, out var parameter))
            return false;
        var translator = new LambdaTranslator(call.Model, entities, entity, parameter) { InlineConstants = true };
        var projection = Projection.TryRead(call.Model, lambda, call.Method.TypeArguments[1], translator, null, call.Invocation.GetLocation());
        // The runtime path binds no value of its own to a seen projection: such a lambda stays refused there. A dialect piece is resolved here,
        // the columns written once per dialect.
        if (projection is null || projection.Pieces.Count > 0 || projection.Columns.Any(c => Placeholder.IsMatch(c)))
            return false;
        var dialectColumns = SeenDialectColumns(projection.Columns, translator.DialectPieces);
        if (dialectColumns is null)
            return false;
        var location = call.Model.GetInterceptableLocation(call.Invocation);
        if (location is null)
            return false;

        var holder = SeenHolder(index);
        var construct = projection.IsAnonymous ? projection.Construct : $"(TElement)(object){projection.Construct}";
        seen.Add(new SeenProjectionModel(holder, entity.FullName, projection.Columns.ToEquatableArray(), translator.Joins.ToEquatableArray(), construct) { DialectColumns = dialectColumns.ToEquatableArray() });
        // Generic in both, as Queryable.Select is: an anonymous result has no name to write.
        interceptors.Add(new InterceptorModel(
            location.GetInterceptsLocationAttributeSyntax(),
            "global::System.Linq.IQueryable<TElement>",
            $"Select_{index}",
            "<TSource, TElement>",
            ["this global::System.Linq.IQueryable<TSource> source", "global::System.Linq.Expressions.Expression<global::System.Func<TSource, TElement>> selector"],
            $"global::System.Linq.Queryable.Select(source, global::Pragmatic.Persistence.Sql.Planning.SqlProjectionMap.Seen(selector, {holder}<TElement>.Map))"));
        return true;
    }

    private static string SeenHolder(int index) => $"SeenProjection_{index}";

    private static readonly Regex SeenPiece = new(@"\{d(\d+)\}", RegexOptions.Compiled);

    /// <summary>
    ///     The columns once per dialect, each piece written as that dialect renders it; empty when no column holds a piece, null when a piece is not
    ///     the translator's or binds a value (the runtime path binds none of a seen projection's own).
    /// </summary>
    private static List<string>? SeenDialectColumns(List<string> columns, List<DialectPiece> pieces)
    {
        if (!columns.Any(c => SeenPiece.IsMatch(c)))
            return [];
        var resolved = new List<string>(columns.Count * SqlDialects.All.Length);
        foreach (var dialect in SqlDialects.All)
        {
            foreach (var column in columns)
            {
                var text = SeenPiece.Replace(column, m => int.Parse(m.Groups[1].Value) is var at && at < pieces.Count ? pieces[at].For(dialect) : m.Value);
                if (SeenPiece.IsMatch(text) || Placeholder.IsMatch(text))
                    return null;
                resolved.Add(text);
            }
        }

        return resolved;
    }

    /// <summary>
    ///     The row a SelectMany reads when it flattens a GroupJoin written on an <c>IQueryable&lt;T&gt;</c> of an entity: the GroupJoin's selector over
    ///     the outer row under <c>t</c> and the group, without the group. Null when the SelectMany's source is no such GroupJoin.
    /// </summary>
    private static RowShape? FlattenedGroupJoin(CallSite call, Func<INamedTypeSymbol, EntityModel?> entities, EntityModel outer, EntityModel inner)
    {
        if (((MemberAccessExpressionSyntax)call.Invocation.Expression).Expression is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax, ArgumentList.Arguments.Count: 4 } source
            || call.Model.GetSymbolInfo(source).Symbol is not IMethodSymbol { Name: "GroupJoin", TypeArguments.Length: 4 } groupJoin || groupJoin.ContainingType.ToDisplayString() != "System.Linq.Queryable"
            || !SymbolEqualityComparer.Default.Equals(groupJoin.TypeArguments[0], outer.Type) || !SymbolEqualityComparer.Default.Equals(groupJoin.TypeArguments[1], inner.Type)
            || source.ArgumentList.Arguments[3].Expression is not LambdaExpressionSyntax { ExpressionBody: not null } selector
            || !TryParameters(call.Model, selector, out var row, out var groupParameter) || groupParameter is null)
            return null;
        var group = new GroupRow(new PendingJoin(inner, "j1", $"\"{inner.Table}\"", [], derived: false));
        var translator = new LambdaTranslator(call.Model, entities, new EntityRow(outer, "t"), row) { InlineConstants = true };
        translator.WithJoined(groupParameter, group, optional: false);
        return translator.FromSelector(selector, groupJoin.TypeArguments[3]) is CompositeRow shape && CompositeRow.HasGroup(shape) && translator.Joins.Count == 0 ? shape.Without(group) : null;
    }

    /// <summary>
    ///     A Select on the groups of a GroupBy (<c>g =&gt; new { g.Key, Count = g.Count() }</c>): read as the compile-time chain reads a grouped
    ///     projection, with the key known only by its type (<see cref="GroupKey.Placeholder" />: the GroupBy may be another layer's), the
    ///     aggregates over the row under <c>t</c>. The runtime puts the key's columns in place of its tokens.
    /// </summary>
    private static bool EmitSeenGroupSelect(List<InterceptorModel> interceptors, List<SeenProjectionModel> seen, CallSite call, Func<INamedTypeSymbol, EntityModel?> entities, int index, LambdaExpressionSyntax lambda, INamedTypeSymbol grouping)
    {
        if (!SymbolEqualityComparer.Default.Equals(grouping.TypeArguments[1], call.Entity) || entities(call.Entity) is not { IsRawShape: false } entity)
            return false;
        var projection = Projection.TryGrouped(call.Model, lambda, call.Method, new EntityRow(entity, "t"), entities, GroupKey.Placeholder(grouping.TypeArguments[0]), null, call.Invocation.GetLocation());
        if (projection is null || projection.Pieces.Count > 0 || projection.Columns.Any(c => Placeholder.IsMatch(c) || c.Contains("{d")))
            return false;
        var location = call.Model.GetInterceptableLocation(call.Invocation);
        if (location is null)
            return false;

        var holder = SeenHolder(index);
        var construct = projection.IsAnonymous ? projection.Construct : $"(TElement)(object){projection.Construct}";
        seen.Add(new SeenProjectionModel(holder, entity.FullName, projection.Columns.ToEquatableArray(), EquatableArray<string>.Empty, construct));
        interceptors.Add(new InterceptorModel(
            location.GetInterceptsLocationAttributeSyntax(),
            "global::System.Linq.IQueryable<TElement>",
            $"Select_{index}",
            "<TSource, TElement>",
            ["this global::System.Linq.IQueryable<TSource> source", "global::System.Linq.Expressions.Expression<global::System.Func<TSource, TElement>> selector"],
            $"global::System.Linq.Queryable.Select(source, global::Pragmatic.Persistence.Sql.Planning.SqlProjectionMap.Seen(selector, {holder}<TElement>.Map))"));
        return true;
    }

    /// <summary>
    ///     The result selector of a Join, LeftJoin or RightJoin written on an <c>IQueryable&lt;T&gt;</c> of an entity, or of a SelectMany over a
    ///     collection navigation: read over the two rows as the compile-time join reads it (the outer under <c>t</c>, the inner under <c>j1</c>, the
    ///     runtime path's alias for its one join), and handed to the runtime as a Select's is. A selector that reads a navigation of either row stays
    ///     refused at runtime: its join would come before the ON clause it needs.
    /// </summary>
    private static bool EmitSeenJoin(List<InterceptorModel> interceptors, List<SeenProjectionModel> seen, CallSite call, Func<INamedTypeSymbol, EntityModel?> entities, int index)
    {
        var selectMany = call.Name == "SelectMany";
        if (call.Name is not ("Join" or "LeftJoin" or "RightJoin") && !selectMany || call.Method.ContainingType.ToDisplayString() != "System.Linq.Queryable")
            return false;
        var arguments = call.Invocation.ArgumentList.Arguments;
        var typeArguments = call.Method.TypeArguments;
        if (selectMany ? typeArguments.Length != 3 || arguments.Count != 2 : typeArguments.Length != 4 || arguments.Count != 4)
            return false;
        if (arguments[arguments.Count - 1].Expression is not LambdaExpressionSyntax { ExpressionBody: not null } resultLambda
            || !TryParameters(call.Model, resultLambda, out var outerParameter, out var innerParameter) || innerParameter is null)
            return false;
        if (entities(call.Entity) is not { IsRawShape: false } outer || typeArguments[1] is not INamedTypeSymbol innerType || entities(innerType) is not { IsRawShape: false } inner)
            return false;

        var innerOptional = call.Name == "LeftJoin";
        var outerOptional = call.Name == "RightJoin";
        RowShape outerRow;
        if (selectMany && FlattenedGroupJoin(call, entities, outer, inner) is { } flattened)
        {
            // The group a GroupJoin kept, flattened: its outer row is the GroupJoin's selector without the group; LEFT with DefaultIfEmpty().
            outerRow = flattened;
            innerOptional = arguments[0].Expression is LambdaExpressionSyntax { ExpressionBody: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "DefaultIfEmpty" } } };
        }
        else if (SymbolEqualityComparer.Default.Equals(typeArguments[0], call.Entity))
            outerRow = new EntityRow(outer, "t", outerOptional);
        else
            return false;

        var translator = new LambdaTranslator(call.Model, entities, outerRow, outerParameter) { InlineConstants = true };
        translator.WithJoined(innerParameter, new EntityRow(inner, "j1", innerOptional), innerOptional);
        var shape = translator.FromSelector(resultLambda, typeArguments[typeArguments.Length - 1]);
        if (shape is null || CompositeRow.HasGroup(shape) || translator.Joins.Count > 0 || translator.JoinedJoins.Count > 0 || translator.DialectPieces.Count > 0)
            return false;
        var projection = Projection.FromShape(shape);
        if (projection.Columns.Any(c => Placeholder.IsMatch(c) || c.Contains("{d")))
            return false;
        var location = call.Model.GetInterceptableLocation(call.Invocation);
        if (location is null)
            return false;

        var holder = SeenHolder(index);
        var construct = projection.IsAnonymous ? projection.Construct : $"(TElement)(object){projection.Construct}";
        seen.Add(new SeenProjectionModel(holder, outer.FullName, projection.Columns.ToEquatableArray(), EquatableArray<string>.Empty, construct));
        const string q = "global::System.Linq.Expressions.Expression<global::System.Func";
        var map = $"global::Pragmatic.Persistence.Sql.Planning.SqlProjectionMap.Seen(result, {holder}<TElement>.Map)";
        interceptors.Add(selectMany
            ? new InterceptorModel(
                location.GetInterceptsLocationAttributeSyntax(),
                "global::System.Linq.IQueryable<TElement>",
                $"SelectMany_{index}",
                "<TSource, TCollection, TElement>",
                ["this global::System.Linq.IQueryable<TSource> source", $"{q}<TSource, global::System.Collections.Generic.IEnumerable<TCollection>>> collection", $"{q}<TSource, TCollection, TElement>> result"],
                $"global::System.Linq.Queryable.SelectMany(source, collection, {map})")
            : new InterceptorModel(
                location.GetInterceptsLocationAttributeSyntax(),
                "global::System.Linq.IQueryable<TElement>",
                $"{call.Name}_{index}",
                "<TOuter, TInner, TKey, TElement>",
                // The optional side is nullable in the selector, as System.Linq declares it.
                ["this global::System.Linq.IQueryable<TOuter> outer", "global::System.Collections.Generic.IEnumerable<TInner> inner", $"{q}<TOuter, TKey>> outerKey", $"{q}<TInner, TKey>> innerKey", $"{q}<TOuter{(outerOptional ? "?" : "")}, TInner{(innerOptional ? "?" : "")}, TElement>> result"],
                $"global::System.Linq.Queryable.{call.Name}(outer, inner, outerKey, innerKey, {map})"));
        return true;
    }
}
