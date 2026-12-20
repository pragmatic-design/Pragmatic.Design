using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     <c>OptionLabels.Label(x.Member)</c>: the label of the option a member of the row holds, in the caller's language, as a declared query's
///     <c>[Filter(ByLabel = true)]</c> and <c>[Sort(ByLabel = true)]</c> compare it (#1134). A subquery on the option's table; a label of type
///     <c>LocalizedString</c> is its JSON's first member of the caller's order (content language, fallback chain, <c>en</c>, supported cultures:
///     #1141), each key written into the text
///     (<c>SqlParamKind.JsonKey</c>: Oracle's <c>JSON_VALUE</c> takes no parameter for its path). An enum marked <c>[OptionSet]</c>: a CASE of its
///     keys, each to its label.
/// </summary>
internal sealed partial class LambdaTranslator
{
    private const string OptionLabelsType = "Pragmatic.Persistence.OptionSets.OptionLabels";

    /// <summary>The method that reads the caller's languages, one call per key the statement names.</summary>
    private const string CallersCulture = "global::Pragmatic.Persistence.OptionSets.OptionLabels.CallersCulture";

    /// <summary>
    ///     True where the fragment is composed into a statement at runtime with values built per call (a specification's leaf, an ordering's key):
    ///     the only place a value may be written into the text, since a plan's statement is prepared once.
    /// </summary>
    public bool ComposedAtRuntime { get; init; }

    private string? OptionLabel(InvocationExpressionSyntax invocation)
    {
        if (!ComposedAtRuntime)
            return Fail(invocation, "an option's label is compared by a declared query's [Filter(ByLabel = true)] or [Sort(ByLabel = true)], which writes the caller's language into the statement; a chain's statement is prepared once");
        if (invocation.ArgumentList.Arguments.Count != 1 || Strip(invocation.ArgumentList.Arguments[0].Expression) is not MemberAccessExpressionSyntax member || !IsOnParameter(member)
            || Strip(member.Expression) is not IdentifierNameSyntax || _row is not EntityRow { Alias: "t", Derived: false } row)
            return Fail(invocation, "the label is of a member of the row: OptionLabels.Label(x.Member)");
        var name = member.Name.Identifier.ValueText;
        if (OptionLabelSources.ForQuery(row.Entity.Type, name) is not { } source)
            return Fail(invocation, $"{name} is not an enum marked [OptionSet], a member marked [TenantOptions], a foreign key to a [Lookup] that names its Label, or a LocalizedString");
        if (source.IsEnum)
            return EnumLabel(invocation, source, row);
        if (source.IsOwnText)
        {
            // The row's own LocalizedString (a [HasDisplayName] name, #1136): its JSON's member in the caller's language, no other table read.
            if (row.Entity.Column(source.Member) is not { } own)
                return Fail(invocation, $"{source.Member} is not a column of {row.Entity.Type.Name}");
            return LocalizedText(own.Select("t"), static text => text);
        }

        if (OptionTableRow.Composed(source, row.Entity, _entities, _model.Compilation, out var problem) is not { } table)
            return Fail(invocation, problem ?? "the option's table is not read");

        var label = $"ol.\"{table.Label.Column}\"";
        if (!source.Localized)
        {
            LastColumn = null;
            return table.Subquery(label);
        }

        return LocalizedText(label, table.Subquery);
    }

    /// <summary>
    ///     How many languages a statement names: the caller's order (<c>OptionLabels.CallersCulture</c>, #1141), its last repeated where it is
    ///     shorter, cut where it is longer.
    /// </summary>
    private const int StatementLanguages = 16;

    /// <summary>
    ///     <paramref name="label" />, a JSON column, read in the caller's order — the content language, its fallback chain, <c>en</c>, the
    ///     supported cultures — each key written into the text, the whole placed by <paramref name="around" /> (the option table's subquery, or
    ///     nothing for the row's own column).
    /// </summary>
    private string LocalizedText(string label, Func<string, string> around)
    {
        var keys = new string[StatementLanguages];
        for (var i = 0; i < keys.Length; i++)
        {
            Add("", "JsonKey", $"{CallersCulture}({i})", isConstant: true);
            keys[i] = "{" + (_parameterPaths.Count - 1) + "}";
        }

        string Coalesced(string format) => "COALESCE(" + string.Join(", ", System.Array.ConvertAll(keys, k => string.Format(System.Globalization.CultureInfo.InvariantCulture, format, label, k))) + ")";
        DialectPieces.Add(new DialectPiece(
            around(Coalesced("json_extract({0}, {1})")),
            around(Coalesced("json_extract_path_text(CAST({0} AS json), {1})")),
            around(Coalesced("JSON_VALUE({0}, {1})")),
            around(Coalesced("JSON_UNQUOTE(JSON_EXTRACT({0}, {1}))")),
            around(Coalesced("JSON_VALUE({0}, {1})"))));
        LastColumn = null;
        return "{d" + (DialectPieces.Count - 1) + "}";
    }

    /// <summary>
    ///     An enum's label: the column holds the option's key, each key is a value and so is its label in the caller's language, both computed by the
    ///     generated <c>{Enum}Options</c> where the values are built (per call). Not named in the lambda: that class is the generator's own output,
    ///     which the compilation the lambda binds in does not have.
    /// </summary>
    private string? EnumLabel(InvocationExpressionSyntax invocation, OptionSets.Models.OptionLabelSource source, EntityRow row)
    {
        if (row.Entity.Column(source.Member) is not { } column)
            return Fail(invocation, $"{source.Member} is not a column of {row.Entity.Type.Name}");
        var text = new System.Text.StringBuilder("CASE ").Append(column.Select("t"));
        foreach (var value in source.EnumMembers)
        {
            Add("", "String", $"{source.OptionsClass}.ToKey({source.EnumType}.{value})", isConstant: true);
            text.Append(" WHEN {").Append(_parameterPaths.Count - 1).Append('}');
            Add("", "String", $"{source.OptionsClass}.Label({source.EnumType}.{value}).Value", isConstant: true);
            text.Append(" THEN {").Append(_parameterPaths.Count - 1).Append('}');
        }

        LastColumn = null;
        return text.Append(" END").ToString();
    }
}
