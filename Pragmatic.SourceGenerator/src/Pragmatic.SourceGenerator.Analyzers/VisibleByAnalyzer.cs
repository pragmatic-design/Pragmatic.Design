using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Pragmatic.SourceGenerator.Analyzers;

/// <summary>
///     Checks <c>[VisibleBy&lt;TDimension&gt;(property)]</c> on an entity: the dimension is one, the property exists, and it holds the
///     dimension's key (<c>PRAG0764</c>–<c>PRAG0766</c>).
/// </summary>
/// <remarks>
///     Matched on the attribute's name, arity and namespace, not on <c>ToDisplayString()</c>: a generic attribute renders with its argument
///     inside it.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class VisibleByAnalyzer : DiagnosticAnalyzer
{
    private const string EntityNamespace = "Pragmatic.Persistence.Entity";
    private const string DimensionInterface = "Pragmatic.Persistence.Visibility.IVisibilityDimension`1";

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(VisibleByDescriptors.NotADimension, VisibleByDescriptors.NoSuchProperty, VisibleByDescriptors.WrongPropertyType);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var dimension = start.Compilation.GetTypeByMetadataName(DimensionInterface);
            if (dimension is not null)
                start.RegisterSymbolAction(c => Analyze(c, dimension), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext context, INamedTypeSymbol dimensionInterface)
    {
        var entity = (INamedTypeSymbol)context.Symbol;
        foreach (var attribute in entity.GetAttributes())
        {
            if (attribute.AttributeClass is not { Name: "VisibleByAttribute", TypeArguments.Length: 1 } attributeClass
                || attributeClass.ContainingNamespace?.ToDisplayString() != EntityNamespace
                || attributeClass.TypeArguments[0] is not INamedTypeSymbol dimension)
                continue;

            var location = attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken).GetLocation() ?? entity.Locations.FirstOrDefault();
            var key = KeyOf(dimension, dimensionInterface);
            if (key is null)
            {
                context.ReportDiagnostic(Diagnostic.Create(VisibleByDescriptors.NotADimension, location, entity.Name, dimension.Name));
                continue;
            }

            if (attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Value is not string name)
                continue;

            var property = PropertyOf(entity, name);
            if (property is null)
            {
                context.ReportDiagnostic(Diagnostic.Create(VisibleByDescriptors.NoSuchProperty, location, entity.Name, dimension.Name, name));
                continue;
            }

            if (!Holds(property.Type, key))
                context.ReportDiagnostic(Diagnostic.Create(VisibleByDescriptors.WrongPropertyType, location,
                    entity.Name, dimension.Name, name, property.Type.ToDisplayString(), key.ToDisplayString()));
        }
    }

    /// <summary>The <c>TKey</c> of the <c>IVisibilityDimension&lt;TKey&gt;</c> the dimension implements; null when it implements none.</summary>
    internal static ITypeSymbol? KeyOf(INamedTypeSymbol dimension, INamedTypeSymbol dimensionInterface)
        => dimension.AllInterfaces.FirstOrDefault(i => SymbolEqualityComparer.Default.Equals(i.OriginalDefinition, dimensionInterface))?.TypeArguments[0];

    private static IPropertySymbol? PropertyOf(INamedTypeSymbol entity, string name)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (type.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property)
                return property;
        }

        return null;
    }

    /// <summary>True when the column is the key's type, or its nullable.</summary>
    private static bool Holds(ITypeSymbol column, ITypeSymbol key)
    {
        if (SymbolEqualityComparer.Default.Equals(column.WithNullableAnnotation(NullableAnnotation.NotAnnotated), key.WithNullableAnnotation(NullableAnnotation.NotAnnotated)))
            return true;
        return column is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
               && SymbolEqualityComparer.Default.Equals(nullable.TypeArguments[0], key);
    }
}
