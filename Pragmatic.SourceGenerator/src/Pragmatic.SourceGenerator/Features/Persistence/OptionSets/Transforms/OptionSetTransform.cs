using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>Reads an enum marked <c>[OptionSet]</c>: each value's key, label key and active flag.</summary>
internal static class OptionSetTransform
{
    public const string OptionSetAttribute = "Pragmatic.Persistence.OptionSets.OptionSetAttribute";

    private const string OptionAttribute = "Pragmatic.Persistence.OptionSets.OptionAttribute";

    public static OptionSetModel? Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        if (context.TargetSymbol is not INamedTypeSymbol { TypeKind: TypeKind.Enum } enumSymbol)
            return null;

        var ns = enumSymbol.ContainingNamespace.IsGlobalNamespace ? "" : enumSymbol.ContainingNamespace.ToDisplayString();
        // The label's translation key follows [FastEnum]'s (I18nNamingHelper), so one translation file serves both.
        var prefix = I18nNamingHelper.DeriveI18nPrefix(ns, enumSymbol.Name);
        var members = ImmutableArray.CreateBuilder<OptionSetMemberModel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? duplicate = null;

        foreach (var field in enumSymbol.GetMembers().OfType<IFieldSymbol>())
        {
            ct.ThrowIfCancellationRequested();
            if (!field.HasConstantValue)
                continue;

            var option = field.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == OptionAttribute);
            var key = KeyOf(field);
            var active = option?.NamedArguments.FirstOrDefault(n => n.Key == "Active").Value.Value as bool? ?? true;
            if (!seen.Add(key))
                duplicate ??= key;

            members.Add(new OptionSetMemberModel
            {
                Name = field.Name,
                Value = Convert.ToString(field.ConstantValue, System.Globalization.CultureInfo.InvariantCulture) ?? "0",
                Key = key,
                LabelKey = prefix + "." + key,
                Active = active,
            });
        }

        return new OptionSetModel
        {
            TypeName = enumSymbol.Name,
            FullTypeName = enumSymbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            Namespace = ns,
            Accessibility = SyntaxFacts(enumSymbol.DeclaredAccessibility),
            Members = members.ToImmutable(),
            DuplicateKey = duplicate,
            IsFlags = enumSymbol.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == "System.FlagsAttribute"),
            ContainingType = enumSymbol.ContainingType?.Name,
            Location = LocationInfo.From((context.TargetNode as EnumDeclarationSyntax)?.Identifier.GetLocation() ?? context.TargetNode.GetLocation()),
        };
    }

    /// <summary>Whether the enum is marked <c>[OptionSet]</c>: stored, sent and written as its keys.</summary>
    public static bool IsOptionSet(ITypeSymbol type)
        => type.TypeKind == TypeKind.Enum && type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == OptionSetAttribute);

    /// <summary>A value's key: what <c>[Option]</c> names, or the field's name in camelCase. The one rule every feature reads.</summary>
    public static string KeyOf(IFieldSymbol field)
        => field.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == OptionAttribute)?.ConstructorArguments.FirstOrDefault().Value as string
           ?? I18nNamingHelper.ToCamelCaseValue(field.Name);

    /// <summary>The generated <c>{Enum}Options</c> class, fully qualified with <c>global::</c>.</summary>
    public static string OptionsClass(INamedTypeSymbol type)
    {
        var name = NamingHelper.AppendSuffix(type.Name, "Options");
        return type.ContainingNamespace is { IsGlobalNamespace: false } ns ? $"global::{ns.ToDisplayString()}.{name}" : $"global::{name}";
    }

    private static string SyntaxFacts(Accessibility accessibility) => accessibility switch
    {
        Accessibility.Public => "public",
        _ => "internal",
    };
}
