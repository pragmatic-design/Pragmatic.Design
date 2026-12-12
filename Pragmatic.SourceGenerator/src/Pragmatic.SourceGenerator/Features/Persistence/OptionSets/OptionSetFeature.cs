using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.I18n;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

/// <summary>Writes <c>{Enum}Options</c> for each enum marked <c>[OptionSet]</c>, or says why it cannot.</summary>
internal static class OptionSetFeature
{
    /// <returns>The option sets this compilation declares, for the features that store and check them.</returns>
    public static IncrementalValuesProvider<OptionSetModel> Register(IncrementalGeneratorInitializationContext context)
    {
        var sets = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                OptionSetTransform.OptionSetAttribute,
                predicate: static (node, _) => node is EnumDeclarationSyntax,
                transform: OptionSetTransform.Transform)
            .Where(static model => model is not null)
            .Select(static (model, _) => model!);

        // The labels come from the translation files, joined here and not in the transform: a translation edited changes the class that
        // carries the labels, not the option set every storage and write feature reads.
        var labelled = sets
            .Combine(I18nFeature.Catalog(context))
            .Select(static (pair, _) => pair.Left with
            {
                Members = [.. pair.Left.Members.Select(m => m with { Label = pair.Right.Of(m.LabelKey) })],
            });

        context.RegisterSourceOutputSafe(labelled, static (ctx, model) =>
        {
            if (model.IsFlags)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.FlagsEnum, model.Location?.ToLocation(), model.TypeName));
            if (model.ContainingType is { } container)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.NestedEnum, model.Location?.ToLocation(), model.TypeName, container));
            if (model.UnstorableKey is { } unstorable)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.UnstorableKey, model.Location?.ToLocation(), model.TypeName, unstorable));
            if (model.DuplicateKey is { } key)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.DuplicateKey, model.Location?.ToLocation(), model.TypeName, key));

            var artifact = new OptionSetTemplate(model).RenderOutput();
            if (!artifact.IsEmpty)
                ctx.AddSource(artifact);
        });

        RegisterLookupActive(context);
        ByLabelPlacement.Register(context);
        return sets;
    }

    /// <summary>
    ///     A lookup table is an option set whose rows come from the database: its Active member must be one a write can read, or the
    ///     check that refuses an inactive row (<c>MutationAutoMapTemplate</c>) is not emitted at all, and that is said here.
    /// </summary>
    private static void RegisterLookupActive(IncrementalGeneratorInitializationContext context)
    {
        var problems = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                LookupActiveReader.LookupAttribute,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, _) => ctx.TargetSymbol is INamedTypeSymbol type
                                              && LookupActiveReader.Read(type) is { Named: { } named, IsBool: false }
                    ? new LookupActiveProblem(type.Name, named, LocationInfo.From(type.Locations.FirstOrDefault()))
                    : null)
            .Where(static problem => problem is not null)
            .Select(static (problem, _) => problem!);

        context.RegisterSourceOutputSafe(problems, static (ctx, problem) =>
            ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.LookupActiveNotABool, problem.Location?.ToLocation(), problem.TypeName, problem.Named)));

        // Its Label member is what a DTO's [OptionLabel] over a key to it reads: one that is not text is refused here, where it is named.
        var labels = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                LookupActiveReader.LookupAttribute,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, _) => ctx.TargetSymbol is INamedTypeSymbol type
                                              && LookupLabelReader.Read(type) is { Named: { } named, IsText: false }
                    ? new LookupLabelProblem(type.Name, named, LocationInfo.From(type.Locations.FirstOrDefault()))
                    : null)
            .Where(static problem => problem is not null)
            .Select(static (problem, _) => problem!);

        context.RegisterSourceOutputSafe(labels, static (ctx, problem) =>
            ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.LookupLabelNotText, problem.Location?.ToLocation(), problem.TypeName, problem.Named)));
    }
}
