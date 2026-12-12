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
///     The computed keys of an ordering: every <c>SqlOrdering&lt;T&gt;.Then(e =&gt; …, descending[, nullsLast])</c> written in this compilation on an
///     entity the engine serves is compiled where it is written, as a specification's leaf is, into a <c>SqlOrderKey</c> and the values it reads,
///     and the call is intercepted to order by them. A declared query's <c>[Sort(ByLabel = true)]</c> writes one (#1134).
/// </summary>
internal static partial class SqlInterceptorGenerator
{
    private const string SqlOrderingType = "Pragmatic.Persistence.Sql.Planning.SqlOrdering`1";

    private static void EmitOrderKeys(List<InterceptorModel> interceptors, List<CompiledPredicateModel> keys, Compilation compilation, Func<INamedTypeSymbol, EntityModel?> lookup, List<Diagnostic> diagnostics)
    {
        if (compilation.GetTypeByMetadataName(SqlOrderingType) is not { } ordering)
            return;
        var count = 0;
        foreach (var tree in compilation.SyntaxTrees.OrderBy(t => t.FilePath, StringComparer.Ordinal))
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var invocation in tree.GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Then" }
                    || invocation.ArgumentList.Arguments.Count is not (2 or 3)
                    || invocation.ArgumentList.Arguments[0].Expression is not LambdaExpressionSyntax lambda
                    || model.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method
                    || !SymbolEqualityComparer.Default.Equals(method.ContainingType.OriginalDefinition, ordering)
                    || method.ContainingType.TypeArguments[0] is not INamedTypeSymbol entityType
                    || lookup(entityType) is not { } entity)
                    continue;
                if (!TryParameter(model, lambda, out var parameter))
                    continue;
                var translator = new LambdaTranslator(model, lookup, new EntityRow(entity, "t"), parameter) { ComposedAtRuntime = true };
                var column = translator.ColumnOf(Body(lambda));
                var why = column is null ? $"'{translator.ErrorExpression ?? lambda.ToString()}' {translator.Error ?? "is outside the translated subset"}"
                    : translator.Joins.Count > 0 ? "it reads a navigation, which a computed ordering key does not join" : null;
                if (why is not null)
                {
                    diagnostics.Add(Diagnostic.Create(Diagnostics.OrderKeyNotCompiled, invocation.GetLocation(), entityType.Name, why));
                    continue;
                }

                if (model.GetInterceptableLocation(invocation) is not { } location)
                    continue;
                var texts = PlanBuilder.CompileLeaf(translator, column!);
                var values = new List<string>();
                for (var i = 0; i < translator.ParameterPaths.Count; i++)
                    values.Add(translator.ParameterIsConstant[i] ? translator.ParameterTexts[i] : "global::Pragmatic.Persistence.Expressions." + translator.ParameterPaths[i].Replace("(lambda)", "(key)"));
                keys.Add(new CompiledPredicateModel($"K{count}", texts[0], texts[1], texts[2], texts[3], texts[4], translator.ParameterKinds.ToEquatableArray(), OrderKey: true));
                var type = entity.FullName;
                var nullsLast = invocation.ArgumentList.Arguments.Count == 3;
                interceptors.Add(new(location.GetInterceptsLocationAttributeSyntax(), $"global::Pragmatic.Persistence.Sql.Planning.SqlOrdering<{type}>", $"OrderKey_{count}", "",
                    [$"this global::Pragmatic.Persistence.Sql.Planning.SqlOrdering<{type}> ordering", $"global::System.Linq.Expressions.Expression<global::System.Func<{type}, string?>> key", "bool descending", .. nullsLast ? new[] { "bool nullsLast" } : []],
                    $"ordering.Then(CompiledPredicates.K{count}, descending, {(nullsLast ? "nullsLast, " : "")}new object?[] {{ {string.Join(", ", values)} }})", BodyOnNextLine: true));
                diagnostics.Add(Diagnostic.Create(Diagnostics.Translated, invocation.GetLocation(), $"SqlOrdering<{entityType.Name}>.Then", texts[0]));
                count++;
            }
        }
    }
}
