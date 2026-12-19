using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>
///     The label of the option an entity's member holds, as a LINQ expression over the row <c>e</c> that EF Core translates (#1134): what a
///     generated <c>[Sort(ByLabel = true)]</c> orders by and a <c>[Filter(ByLabel = true)]</c> compares.
/// </summary>
/// <remarks>
///     <para>
///         An enum's labels are known before the query runs: <c>{Enum}Options.Label(value).Value</c>, in the caller's culture with its
///         fallback chain, read into locals (<see cref="Locals" />) that the query compares as parameters, so a label sorts as the response
///         shows it: an enum's label ships with the application, so it is the interface language. A table's label is stored content, a
///         subquery on <c>OptionLabels.Table</c> read by <c>OptionLabels.Text</c> under <c>OptionLabels.Culture</c>, which
///         <c>OptionLabels.InCallersCulture</c> binds around the lambda to the caller's content-language order (#1141).
///     </para>
/// </remarks>
internal static class OptionLabelKey
{
    private const string Labels = "global::Pragmatic.Persistence.OptionSets.OptionLabels";
    private const string Queryable = "global::System.Linq.Queryable";

    /// <summary>The locals an enum's key reads, named after <paramref name="owner" /> (the query's property): an enum's labels; none for a table.</summary>
    public static IEnumerable<(string Name, string Value)> Locals(OptionLabelSource source, string owner)
        => source.IsEnum
            ? source.EnumMembers.Select(m => (Local(owner, m), $"{source.OptionsClass}.Label({source.EnumType}.{m}).Value"))
            : [];

    /// <summary>The label of the row <c>e</c>, a <c>string?</c>.</summary>
    public static string Body(OptionLabelSource source, string owner)
    {
        if (source.IsEnum)
        {
            var arms = source.EnumMembers.Select(m => $"e.{source.Member} == {source.EnumType}.{m} ? {Local(owner, m)} : ");
            return $"({string.Concat(arms)}(string?)null)";
        }

        // The row's own LocalizedString (a [HasDisplayName] name, #1136): read in one language as a table's label is, without the subquery.
        if (source.IsOwnText)
            return $"{Labels}.Text(e.{source.Member}, {Labels}.Culture)";

        var set = source.Set is null ? "" : $"option.Set == {SymbolDisplay.FormatLiteral(source.Set, quote: true)} && ";
        var rows = $"{Queryable}.Where({Labels}.Table<global::{source.Table}>(), option => {set}option.{source.TableKey} == e.{source.Member})";
        var label = source.Localized ? $"{Labels}.Text(option.{source.TableLabel}, {Labels}.Culture)" : $"option.{source.TableLabel}";
        return $"{Queryable}.FirstOrDefault({Queryable}.Select({rows}, option => {label}))";
    }

    /// <summary><paramref name="body" /> as the lambda over <paramref name="entity" />'s row a query method takes, the caller's culture bound.</summary>
    public static string Lambda(string entity, string result, string body)
        => $"{Labels}.InCallersCulture<global::{entity}, {result}>(e => {body})";

    private static string Local(string owner, string member) => $"__{owner}_{member}";
}
