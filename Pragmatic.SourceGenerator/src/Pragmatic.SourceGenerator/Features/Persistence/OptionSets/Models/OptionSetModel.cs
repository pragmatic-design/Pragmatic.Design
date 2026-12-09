using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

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

    /// <summary>Where a diagnostic about the enum points.</summary>
    public LocationInfo? Location { get; init; }

    /// <summary>Whether the class can be written.</summary>
    public bool IsValid => DuplicateKey is null && !IsFlags && Members.Count > 0;
}
