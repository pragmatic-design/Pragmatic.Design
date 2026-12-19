using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using EngineReadModel = Pragmatic.SourceGenerator.Features.Persistence.Models.EngineReadModel;
using ShapeSourceModel = Pragmatic.SourceGenerator.Features.Persistence.Models.ShapeSourceModel;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     The shadow binding: the members of Pragmatic's entities are this generator's own output (Persistence's shape), which the
///     compilation it is handed does not have. Those files, as Persistence emits them, are added to a private compilation, with what
///     this feature emits for the Sql engine (repositories, hierarchies, grids, the declared queries' shape, each boundary's
///     registration). The incremental call sites were bound without them (a chain reading <c>r.Property</c> did not bind at all), so
///     the chains are bound again there, with the entities, the declared queries, the DTOs and the functions read from it.
/// </summary>
internal static partial class SqlInterceptorGenerator
{
    private static bool WithPragmaticShape(SourceProductionContext spc, EquatableArray<ShapeSourceModel> shapeSources, EquatableArray<EngineReadModel> engineReads, ref Compilation compilation, ref ImmutableArray<CallSite?> calls,
        ref ImmutableArray<INamedTypeSymbol> entityTypes, ref ImmutableArray<IMethodSymbol> queries, ref ImmutableArray<INamedTypeSymbol> dtos, ref ImmutableArray<IMethodSymbol> functionMethods, bool snakeCase)
    {
        // The entities' shape is what Persistence emits for every engine a compilation references (EntityShapeArtifacts). With none
        // referenced nobody declares it, and a chain over a Pragmatic entity reads members that do not exist.
        if (shapeSources.IsDefaultOrEmpty)
        {
            if (compilation.GetTypeByMetadataName(PragmaticShape.EntityAttribute) is not null)
                ReportHiddenShape(spc, compilation);
            return false;
        }

        var options = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
        var written = compilation.SyntaxTrees.ToList();
        var shapeTrees = shapeSources.Select(shape => CSharpSyntaxTree.ParseText(shape.Text, options, shape.HintName, cancellationToken: spc.CancellationToken)).ToList();
        // The engine choice itself is reported by Pragmatic's generator (PRAG0743, PRAG0744), which sees the module's metadata too.
        var engines = PragmaticEngines.Of(compilation);
        // What this feature emits for Pragmatic's entities on the Sql engine; the shape itself is bound against, not emitted again.
        var shapes = new List<(string Hint, string Source)>();
        // Pragmatic's read repository per entity, as chains this generator binds and intercepts like the application's (PragmaticReadRepository).
        // Their declared queries' shape too (PragmaticQuery), which the repository's RunAsync dispatches on; their grids with them.
        var repositories = new List<(string Hint, string Source)>();
        if (PragmaticReadRepository.Applies(compilation))
        {
            // A trait's child and its list query exist only with the shape: both are read from that one compilation, so the query is the child's.
            var shaped = compilation.AddSyntaxTrees(shapeTrees);
            var declared = PragmaticQuery.Read(compilation, PragmaticEngine.Sql, shaped);
            declared.AddRange(PragmaticQuery.Read(shaped, PragmaticEngine.Sql, shaped).Where(q => q.Type.DeclaringSyntaxReferences.Any(r => shapeTrees.Contains(r.SyntaxTree))));
            foreach (var query in declared)
            {
                query.SnakeCase = EntityModel.ConventionApplies(query.Entity, snakeCase);
                shapes.Add(query.Shape());
                if (query.Unsupported is { } why)
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.QueryNotCompiled, ReportableLocation(query.Type, compilation), query.Type.Name, why));
            }

            var served = AllTypes(compilation.GlobalNamespace).Where(t => t.DeclaringSyntaxReferences.Length > 0 && PragmaticShape.IsPragmaticEntity(t) && engines.Serves(t, PragmaticEngine.Sql)).ToList();
            served.AddRange(ShapeDeclaredEntities(compilation, shaped, shapeTrees).Where(t => engines.Serves(t, PragmaticEngine.Sql))); // a trait's child (TraitEngineChildren)
            shapes.AddRange(PragmaticRegistration.Sql.For(compilation, served)); // each boundary's unit of work and repositories, keyed by the boundary
            foreach (var audited in PragmaticRegistration.Sql.AuditedWithoutTrail(compilation, served))
                spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.AuditedWithoutTrail, audited.Locations.FirstOrDefault(l => l.IsInSource) ?? Location.None,
                    audited.Name, PragmaticPermissions.BoundaryOf(audited)!.Name));
            var loads = CompiledLoads(spc, compilation, engines);
            // The grid filters (#946): their half is a shape (its specification's leaves compiled with the others'), and the members they sort by
            // are keys of their entity's repository, which PageAsync maps an ordering to.
            var gridFilters = PragmaticGridFilter.Read(compilation, PragmaticEngine.Sql, spc.CancellationToken);
            foreach (var filter in gridFilters)
            {
                shapes.Add(filter.SourceText(new("Pragmatic.Persistence.Sql", "Sql engine", "SqlGridFilter")));
                foreach (var member in filter.SortMembers)
                {
                    if (PragmaticReadRepository.Unkeyed(filter.Entity, member) is { } why)
                        spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.GridPartlyCompiled, ReportableLocation(filter.Type, compilation), filter.Type.Name, why));
                }
            }

            // An update import's key lookup (#1142): a specification whose leaf is compiled with the others'.
            shapes.AddRange(Interchange.ImportKeySources.For(served));

            // The grid adapters (#947) read through PageAsync as well: the properties they sort by are keys of the repository too. A path through a
            // navigation is not one of their fields (PragmaticGrid omits it), so each has a column of the entity's table.
            var grids = PragmaticGrid.Read(compilation, PragmaticEngine.Sql);

            foreach (var entity in served)
            {
                // The sets of paths the invokers read the entity with: its [LoadEntity]s here, and the mutations' loads (EngineReadModel).
                var entityName = entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
                var includeSets = loads.Where(l => SymbolEqualityComparer.Default.Equals(l.Entity, entity)).Select(l => (IReadOnlyList<string>)l.Includes)
                    .Concat(engineReads.Where(r => r.EntityFullTypeName == entityName).Select(r => (IReadOnlyList<string>)r.Paths.AsImmutableArray()));
                // Its collections as the shape declares them: the navigations a [Relation] generates are members only there.
                var asShaped = shaped.GetTypeByMetadataName(entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted))) ?? entity;
                // By name: a query a shape file declares (a trait's list query, a [Resource]'s read) is of the shaped compilation, its entity
                // too, and a symbol of one compilation is never equal to the same type's symbol of another.
                var ofEntity = declared.Where(q => q.Entity.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) == entityName).ToList();
                var sortMembers = gridFilters.Where(f => SymbolEqualityComparer.Default.Equals(f.Entity, entity)).SelectMany(f => f.SortMembers)
                    .Concat(grids.Where(g => SymbolEqualityComparer.Default.Equals(g.Entity, entity)).SelectMany(g => g.SortProperties()));
                if (PragmaticReadRepository.For(entity, asShaped, ofEntity, includeSets, sortMembers, EntityModel.ConventionApplies(entity, snakeCase)) is { } repository)
                    repositories.Add(repository);
                if (PragmaticHierarchy.For(entity, "Pragmatic.Persistence.Sql", "global::Pragmatic.Persistence.Sql.SqlSession", "global::Pragmatic.Persistence.Sql.Functions.SqlHierarchy.KeysAsync") is { } hierarchy)
                    repositories.Add(hierarchy); // its chains are bound and intercepted, as a repository's
            }

            // Their grid adapters (PragmaticGrid), whose LoadAsync is a chain bound and intercepted the same way.
            foreach (var grid in grids)
            {
                grid.SnakeCase = EntityModel.ConventionApplies(grid.Entity, snakeCase);
                repositories.Add(grid.Source());
                foreach (var omitted in grid.Omitted)
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.GridPartlyCompiled, grid.Type.Locations.FirstOrDefault() ?? Location.None, grid.Type.Name, omitted));
            }
        }

        var trees = new List<SyntaxTree>(shapeTrees);
        trees.AddRange(RuleSources.Referenced(compilation, options)); // another module's rules, as source: bound here, never emitted
        foreach (var (hint, text) in shapes.Concat(repositories))
        {
            spc.AddSource(hint, text);
            var tree = CSharpSyntaxTree.ParseText(text, options, hint, cancellationToken: spc.CancellationToken);
            trees.Add(tree);
            if (repositories.Any(r => r.Hint == hint))
                written.Add(tree); // its chains are bound and intercepted with the application's
        }

        compilation = compilation.AddSyntaxTrees(trees);
        entityTypes = Rebound(entityTypes, compilation);
        queries = Rebound(queries, compilation);
        dtos = Rebound(dtos, compilation);
        functionMethods = Rebound(functionMethods, compilation);
        calls = BindAgain(written, compilation, spc.CancellationToken);
        return true;
    }

    /// <summary>
    ///     With no engine's bridge referenced nobody declares the entities' members: a chain reading them does not bind and would run
    ///     nothing. Each operator whose receiver is a SqlQuery of a Pragmatic entity and that does not bind itself is reported (PRAG3029),
    ///     once per chain: the operators after it do not bind their receiver either.
    /// </summary>
    private static void ReportHiddenShape(SourceProductionContext spc, Compilation compilation)
    {
        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var invocation in tree.GetRoot(spc.CancellationToken).DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax access || model.GetSymbolInfo(invocation, spc.CancellationToken).Symbol is not null)
                    continue;
                if (access.Expression is InvocationExpressionSyntax previous && model.GetSymbolInfo(previous, spc.CancellationToken).Symbol is null)
                    continue; // reported at the operator that failed first (its type is the candidate's, so the receiver still reads as a SqlQuery)
                if (model.GetTypeInfo(access.Expression, spc.CancellationToken).Type is INamedTypeSymbol { Name: "SqlQuery", TypeArguments.Length: 1 } receiver
                    && PragmaticShape.IsPragmaticEntity(receiver.TypeArguments[0]))
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.ChainOverHiddenShape, access.Name.GetLocation(), access.Name.Identifier.ValueText, receiver.ToDisplayString()));
            }
        }
    }

    /// <summary>
    ///     The loads with an <c>Include</c> of the entities this engine serves that it compiles a read for: a load by key of an entity declared
    ///     here. Every other one is reported (PRAG3036), since its invoker would ask for a read nobody compiled.
    /// </summary>
    private static List<LoadIncludes.Declaration> CompiledLoads(SourceProductionContext spc, Compilation compilation, PragmaticEngines engines)
    {
        var compiled = new List<LoadIncludes.Declaration>();
        foreach (var load in LoadIncludes.Read(compilation).Where(l => engines.Serves(l.Entity, PragmaticEngine.Sql)))
        {
            var why = load.Unsupported ?? (load.Entity.DeclaringSyntaxReferences.Length == 0
                ? $"{load.Entity.Name} is declared in another assembly, whose repository is compiled without this load; declare the operation in the entity's assembly"
                : null);
            if (why is null)
                compiled.Add(load);
            else
                spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.LoadIncludeNotCompiled, load.Location, load.Attribute, load.Entity.Name, load.Operation.Name, why));
        }

        return compiled;
    }

    /// <summary>
    ///     The Pragmatic entities a shape file declares by itself, not a part of a type the application declares: a trait's child the engine persists
    ///     (<c>TraitEngineChildren</c>), which exists in no compilation but the one with the shape. Its symbols are of that compilation, so whatever
    ///     groups them with the application's entities compares names (<see cref="PragmaticRegistration" />).
    /// </summary>
    internal static List<INamedTypeSymbol> ShapeDeclaredEntities(Compilation compilation, Compilation shaped, List<SyntaxTree> shapeTrees)
    {
        var entities = new List<INamedTypeSymbol>();
        foreach (var tree in shapeTrees)
        {
            var model = shaped.GetSemanticModel(tree);
            foreach (var declaration in tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (model.GetDeclaredSymbol(declaration) is { } type && PragmaticShape.IsPragmaticEntity(type)
                    && compilation.GetTypeByMetadataName(type.ToDisplayString()) is null && !entities.Contains(type, SymbolEqualityComparer.Default))
                    entities.Add(type);
            }
        }

        return entities;
    }

    /// <summary>
    ///     Where a diagnostic on <paramref name="type" /> may be reported: its declaration in <paramref name="compilation" />, or none for a type a
    ///     shape file declares (a trait's list query), which is not in the compilation the generator is handed: Roslyn refuses that location and
    ///     drops the generator's whole output with it.
    /// </summary>
    internal static Location ReportableLocation(INamedTypeSymbol type, Compilation compilation)
        => type.Locations.FirstOrDefault(l => l.SourceTree is not null && compilation.ContainsSyntaxTree(l.SourceTree)) ?? Location.None;

    /// <summary>The same declarations in <paramref name="compilation" />, by their documentation id.</summary>
    private static ImmutableArray<T> Rebound<T>(ImmutableArray<T> symbols, Compilation compilation) where T : class, ISymbol
        => symbols.Select(s => DocumentationCommentId.CreateDeclarationId(s) is { } id ? DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) as T : null)
            .Where(s => s is not null).Select(s => s!).ToImmutableArray();

    /// <summary>Every call site of the written files, bound in <paramref name="compilation" />.</summary>
    private static ImmutableArray<CallSite?> BindAgain(List<SyntaxTree> written, Compilation compilation, CancellationToken ct)
    {
        var calls = ImmutableArray.CreateBuilder<CallSite?>();
        foreach (var tree in written)
        {
            var model = compilation.GetSemanticModel(tree);
            foreach (var invocation in tree.GetRoot(ct).DescendantNodes().OfType<InvocationExpressionSyntax>().Where(i => i.Expression is MemberAccessExpressionSyntax))
            {
                if (CallSite.TryCreate(invocation, model, ct) is { } call)
                    calls.Add(call);
            }
        }

        return calls.ToImmutable();
    }
}
