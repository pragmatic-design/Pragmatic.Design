using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>An enum marked <c>[OptionSet]</c>: what its <c>{Enum}Options</c> class is written from, or why it cannot be.</summary>
internal sealed record OptionSetModel
{
    /// <summary>The enum's simple name.</summary>
    public required string TypeName { get; init; }

    /// <summary>The enum, fully qualified with <c>global::</c>.</summary>
    public required string FullTypeName { get; init; }

    /// <summary>The enum's namespace; empty for the global one.</summary>
    public required string Namespace { get; init; }

    /// <summary>The enum's accessibility, as C# spells it.</summary>
    public required string Accessibility { get; init; }

    /// <summary>The values, in declaration order.</summary>
    public EquatableArray<OptionSetMemberModel> Members { get; init; } = EquatableArray<OptionSetMemberModel>.Empty;

    /// <summary>The key two values share (PRAG0643); null when every key is unique.</summary>
    public string? DuplicateKey { get; init; }

    /// <summary>The enum is <c>[Flags]</c> (PRAG0644): a combination has no single key.</summary>
    public bool IsFlags { get; init; }

    /// <summary>The type the enum is declared in (PRAG0645); null for one declared in a namespace.</summary>
    public string? ContainingType { get; init; }

    /// <summary>A key the column cannot hold (PRAG0646): empty, or longer than <c>OptionSetTransform.KeyMaxLength</c>.</summary>
    public string? UnstorableKey { get; init; }

    /// <summary>Where a diagnostic about the enum points.</summary>
    public LocationInfo? Location { get; init; }

    /// <summary>Whether the class can be written.</summary>
    public bool IsValid => DuplicateKey is null && !IsFlags && ContainingType is null && UnstorableKey is null && Members.Count > 0;

    /// <summary>The nested JSON converter, fully qualified without <c>global::</c>, as the converter registration names it.</summary>
    public string JsonConverterName => (Namespace.Length > 0 ? Namespace + "." : "") + ClassName + ".Json";

    /// <summary>The generated class: <c>{Enum}Options</c>.</summary>
    public string ClassName => OptionSetNaming.ClassName(TypeName);
}
