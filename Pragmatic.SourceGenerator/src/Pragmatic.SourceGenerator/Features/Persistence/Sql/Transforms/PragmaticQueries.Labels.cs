using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     A declared query's sorts and filters by an option's label (<c>[Sort(ByLabel = true)]</c>, <c>[Filter(ByLabel = true)]</c>, #1134): the label as a
///     C# expression on the row <c>e</c>, <c>OptionLabels.Label(e.Member)</c>, which the engine compiles where the shape writes it: a CASE of an enum's
///     keys, a subquery on an option's table (<c>LambdaTranslator.OptionLabels.cs</c>).
/// </summary>
internal sealed partial class PragmaticQuery
{
    private readonly Dictionary<string, string> _labelKeys = new(System.StringComparer.Ordinal);

    /// <summary>The properties that sort or filter by a label, in the order they are read: an engine that computes none refuses the query.</summary>
    internal List<string> LabelProperties { get; } = [];

    /// <summary>The key a sort by label orders by (<c>e =&gt; …</c>'s body); null for a sort by a column.</summary>
    internal string? LabelKeyOf(string sort) => _labelKeys.TryGetValue(sort, out var key) ? key : null;

    /// <summary>
    ///     The label of the option <paramref name="path" /> holds, as an expression on <c>e</c>; null, the query refused, when the member holds no option
    ///     (Pragmatic's generator reports PRAG0654 at the property).
    /// </summary>
    private string? LabelOf(IPropertySymbol property, string path)
    {
        LabelProperties.Add(property.Name);
        if (path.Contains('.') || OptionLabelSources.ForQuery(Entity, path) is null)
        {
            Unsupported ??= $"{property.Name} sorts or filters by the label of {path}, which holds no option (PRAG0654)";
            return null;
        }

        return $"global::Pragmatic.Persistence.OptionSets.OptionLabels.Label(e.{path})";
    }
}
