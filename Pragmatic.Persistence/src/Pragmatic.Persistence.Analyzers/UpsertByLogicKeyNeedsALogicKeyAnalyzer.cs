using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Pragmatic.Persistence.Analyzers;

/// <summary>
///     <c>UpsertByLogicKeyAsync</c> on an entity that declares no <c>[LogicKey]</c> (PRAG0689).
/// </summary>
/// <remarks>
///     <para>
///         The member is on <c>IBulkRepository&lt;T&gt;</c>, so it is offered for every entity; the generated repository of one without a
///         domain key throws <c>NotSupportedException</c>. The entity is the type argument of the <c>IBulkRepository&lt;T&gt;</c> the call
///         goes through, whether the receiver is the interface or a class implementing it.
///     </para>
///     <para>
///         A domain key is a property of the entity marked <c>[LogicKey]</c>, or <c>[LogicKey]</c> on the class, the form that names the
///         parts. A type parameter is not reported: in generic code the entity is not known.
///     </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UpsertByLogicKeyNeedsALogicKeyAnalyzer : DiagnosticAnalyzer
{
    private const string BulkRepository = "Pragmatic.Persistence.Repository.IBulkRepository`1";
    private const string LogicKeyAttribute = "Pragmatic.Persistence.Entity.LogicKeyAttribute";
    private const string MethodName = "UpsertByLogicKeyAsync";

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(DiagnosticDescriptors.UpsertByLogicKeyNeedsALogicKey);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(static start =>
        {
            var bulk = start.Compilation.GetTypeByMetadataName(BulkRepository);
            var logicKey = start.Compilation.GetTypeByMetadataName(LogicKeyAttribute);
            if (bulk is null || logicKey is null)
                return;

            start.RegisterOperationAction(ctx => AnalyzeInvocation(ctx, bulk, logicKey), OperationKind.Invocation);
        });
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol bulk, INamedTypeSymbol logicKey)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (invocation.TargetMethod.Name != MethodName)
            return;

        if (EntityOf(invocation.TargetMethod.ContainingType, bulk) is not INamedTypeSymbol entity)
            return;

        if (DeclaresALogicKey(entity, logicKey))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            DiagnosticDescriptors.UpsertByLogicKeyNeedsALogicKey,
            invocation.Syntax.GetLocation(),
            entity.Name));
    }

    /// <summary>The <c>T</c> of the <c>IBulkRepository&lt;T&gt;</c> the method belongs to: the type itself, or one it implements.</summary>
    private static ITypeSymbol? EntityOf(INamedTypeSymbol container, INamedTypeSymbol bulk)
    {
        if (SymbolEqualityComparer.Default.Equals(container.OriginalDefinition, bulk))
            return container.TypeArguments[0];

        return container.AllInterfaces
            .FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, bulk))
            ?.TypeArguments[0];
    }

    /// <summary>The same reading as the generator's <c>EntityTransform.CollectLogicKeys</c>: the class, then its own properties.</summary>
    /// <remarks>
    ///     A base type is not read, because the generator does not read it either: a key the analyzer accepted and the repository does not
    ///     have would pass the build and throw at run time, the failure this diagnostic exists to prevent.
    /// </remarks>
    private static bool DeclaresALogicKey(INamedTypeSymbol entity, INamedTypeSymbol logicKey)
        => HasAttribute(entity, logicKey)
           || entity.GetMembers().OfType<IPropertySymbol>().Any(p => HasAttribute(p, logicKey));

    private static bool HasAttribute(ISymbol symbol, INamedTypeSymbol attribute)
        => symbol.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));
}
