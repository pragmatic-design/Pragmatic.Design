using System;
using System.Collections.Generic;
using System.Linq;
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
        if (!SymbolEqualityComparer.Default.Equals(call.Method.TypeArguments[0], call.Entity) || entities(call.Entity) is not { IsRawShape: false } entity)
            return false;
        if (!TryParameter(call.Model, lambda, out var parameter))
            return false;
        var translator = new LambdaTranslator(call.Model, entities, entity, parameter) { InlineConstants = true };
        var projection = Projection.TryRead(call.Model, lambda, call.Method.TypeArguments[1], translator, null, call.Invocation.GetLocation());
        // The runtime path binds no value of its own to a seen projection and renders no dialect piece: such a lambda stays refused there.
        if (projection is null || projection.Pieces.Count > 0 || translator.DialectPieces.Count > 0 || projection.Columns.Any(c => Placeholder.IsMatch(c) || c.Contains("{d")))
            return false;
        var location = call.Model.GetInterceptableLocation(call.Invocation);
        if (location is null)
            return false;

        var holder = $"SeenProjection_{index}";
        var construct = projection.IsAnonymous ? projection.Construct : $"(TElement)(object){projection.Construct}";
        seen.Add(new SeenProjectionModel(holder, entity.FullName, projection.Columns.ToEquatableArray(), translator.Joins.ToEquatableArray(), construct));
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
}
