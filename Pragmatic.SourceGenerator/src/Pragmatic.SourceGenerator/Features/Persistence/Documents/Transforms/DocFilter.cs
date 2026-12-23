using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

/// <summary>A value in a condition: C# code that computes it from constants and the chain's slots (<c>s</c>), or BSON null.</summary>
internal sealed class DocValue
{
    public DocValue(string code, bool isNull = false)
    {
        Code = code;
        IsNull = isNull;
    }

    public string Code { get; }

    public bool IsNull { get; }

    public static readonly DocValue Null = new("null", isNull: true);
}

/// <summary>
///     A condition of a document filter, independent of the backend: a comparison, a logical combination, a membership, a text match, an
///     embedded array's element condition. <see cref="Render" /> writes the C# statements that put it into the open filter document for MongoDB
///     (<c>w</c> the writer, <c>s</c> the slots); another backend renders the same tree its own way.
/// </summary>
internal abstract class DocCondition
{
    private const string Values = "global::Pragmatic.Persistence.Documents.Conversion.DocValues";

    public abstract void Render(StringBuilder source, string indent);

    /// <summary>The condition in Cosmos DB's SQL over <paramref name="root" /> (<c>c</c>, or an EXISTS subquery's element), its values as parameters.</summary>
    public abstract string RenderCosmos(DocCosmosText context, string root);

    /// <summary>The condition as MongoDB's query language, for the PRAG3199 note.</summary>
    public abstract string Describe();

    /// <summary>The conditions of a filter: none (null), one, or several under <c>$and</c>.</summary>
    public static DocCondition? All(List<DocCondition> conditions)
        => conditions.Count == 0 ? null : conditions.Count == 1 ? conditions[0] : new DocLogical("$and", conditions);

    /// <summary>A field compared with a value; with <paramref name="key" />, the field of that name (known at runtime) under the field at <paramref name="path" />.</summary>
    internal sealed class Compare(string path, string op, DocValue value, DocValue? key = null) : DocCondition
    {
        public override void Render(StringBuilder source, string indent)
        {
            var write = value.IsNull ? $"w.WriteNull(\"{op}\");" : $"{Values}.Write(w, \"{op}\", {value.Code});";
            if (path.Length == 0)
            {
                source.AppendLine(indent + write); // an element of an array of values, inside $elemMatch
                return;
            }

            source.AppendLine($"{indent}w.StartDocument({MongoPath(path, key)});");
            source.AppendLine($"{indent}{write}");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        public override string Describe() => path.Length == 0 ? $"{{ {op}: {Show(value)} }}" : $"{{ {Shown(path, key)}: {{ {op}: {Show(value)} }} }}";

        public override string RenderCosmos(DocCosmosText context, string root)
        {
            var target = CosmosPath(context, path, root, key);
            if (value.IsNull)
                return op == "$eq" ? $"(NOT IS_DEFINED({target}) OR IS_NULL({target}))" : $"(IS_DEFINED({target}) AND NOT IS_NULL({target}))"; // null or missing, as MongoDB's { $eq: null }
            return $"{target} {DocCosmosText.Operator(op)} {context.Value(value)}";
        }

        /// <summary>The value an equality on <paramref name="field" /> compares with (a partition key's), or null.</summary>
        public DocValue? EqualityOn(string field) => op == "$eq" && key is null && path == field && !value.IsNull ? value : null;
    }

    /// <summary>A field among a list's values; <paramref name="element" /> converts one value <c>x</c> to its stored form (an enum's Int32, an option set's key).</summary>
    internal sealed class In(string path, DocValue list, string? element) : DocCondition
    {
        public override void Render(StringBuilder source, string indent)
        {
            var values = element is not null ? $"global::System.Linq.Enumerable.Select({list.Code}, static x => {element})" : list.Code;
            source.AppendLine($"{indent}w.StartDocument({DocTypeEmitter.Literal(path)});");
            source.AppendLine($"{indent}{Values}.WriteArray(w, \"$in\", {values}, {Values}.Write);");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        public override string Describe() => $"{{ {path}: {{ $in: [list] }} }}";

        public override string RenderCosmos(DocCosmosText context, string root)
        {
            var values = element is not null ? $"global::System.Linq.Enumerable.Select({list.Code}, static x => {element})" : list.Code;
            var parameter = context.Parameter($"global::Pragmatic.Persistence.Documents.Conversion.DocJson.WriteArray(w, {values}, global::Pragmatic.Persistence.Documents.Conversion.DocJson.WriteValue)");
            return $"ARRAY_CONTAINS({parameter}, {DocCosmosText.Path(path, root)})";
        }
    }

    /// <summary>A text match: Contains, StartsWith, EndsWith, or (both anchors) an equality; <paramref name="ignoreCase" /> for a field's ToLower().</summary>
    /// <summary>
    ///     A text match: Contains, StartsWith, EndsWith, or (both anchors) an equality; <paramref name="ignoreCase" /> for a field's ToLower(); with
    ///     <paramref name="key" />, the field of that name under the field at <paramref name="path" />, as <see cref="Compare" />'s.
    /// </summary>
    internal sealed class Match(string path, DocValue text, bool start, bool end, bool ignoreCase = false, DocValue? key = null) : DocCondition
    {
        public override void Render(StringBuilder source, string indent)
        {
            source.AppendLine($"{indent}w.StartDocument({MongoPath(path, key)});");
            source.AppendLine($"{indent}{Values}.WriteMatch(w, {text.Code}, {(start ? "true" : "false")}, {(end ? "true" : "false")}{(ignoreCase ? ", true" : "")});");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        public override string Describe() => $"{{ {Shown(path, key)}: {{ $regex: {(start ? "^" : "")}text{(end ? "$" : "")}{(ignoreCase ? ", $options: i" : "")} }} }}";

        public override string RenderCosmos(DocCosmosText context, string root)
        {
            var target = CosmosPath(context, path, root, key);
            var parameter = context.Parameter($"global::Pragmatic.Persistence.Documents.Conversion.DocJson.WriteText(w, {text.Code})");
            var function = start && end ? "STRINGEQUALS" : start ? "STARTSWITH" : end ? "ENDSWITH" : "CONTAINS"; // the text as it is; the case as asked
            return $"{function}({target}, {parameter}{(ignoreCase ? ", true" : "")})";
        }
    }

    internal sealed class ElemMatch(string path, DocCondition inner) : DocCondition
    {
        public override void Render(StringBuilder source, string indent)
        {
            source.AppendLine($"{indent}w.StartDocument({DocTypeEmitter.Literal(path)});");
            source.AppendLine($"{indent}w.StartDocument(\"$elemMatch\");");
            inner.Render(source, indent + "    ");
            source.AppendLine($"{indent}w.EndDocument();");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        public override string Describe() => $"{{ {path}: {{ $elemMatch: {inner.Describe()} }} }}";

        public override string RenderCosmos(DocCosmosText context, string root)
        {
            var alias = context.NextAlias();
            return $"EXISTS(SELECT VALUE {alias} FROM {alias} IN {DocCosmosText.Path(path, root)} WHERE {inner.RenderCosmos(context, alias)})";
        }
    }

    /// <summary><c>Any()</c> on an array: it has a first element.</summary>
    internal sealed class NonEmpty(string path) : DocCondition
    {
        public override void Render(StringBuilder source, string indent)
        {
            source.AppendLine($"{indent}w.StartDocument({DocTypeEmitter.Literal(path + ".0")});");
            source.AppendLine($"{indent}w.Write(\"$exists\", true);");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        public override string Describe() => $"{{ {path}.0: {{ $exists: true }} }}";

        public override string RenderCosmos(DocCosmosText context, string root) => $"ARRAY_LENGTH({DocCosmosText.Path(path, root)}) > 0";
    }

    /// <summary>
    ///     A condition that is the constant <c>true</c> or <c>false</c> (#538). The translator folds it out of every combination, so it reaches a
    ///     filter only as the whole of one: true writes nothing (every document), false a top-level <c>$expr: false</c> (none).
    /// </summary>
    internal sealed class Constant(bool value) : DocCondition
    {
        public bool Value { get; } = value;

        public override void Render(StringBuilder source, string indent)
        {
            if (!Value)
                source.AppendLine($"{indent}w.Write(\"$expr\", false);");
        }

        public override string Describe() => Value ? "{ }" : "{ $expr: false }";

        public override string RenderCosmos(DocCosmosText context, string root) => Value ? "true" : "false";
    }

    private static string Show(DocValue value) => value.IsNull ? "null" : value.Code.Contains("s[") ? "@arg" : value.Code;

    /// <summary>
    ///     MongoDB's path, as the C# that names it: the literal; with a key known at runtime, the path under it built where the filter is written,
    ///     the key checked as one field's name (<c>DocFieldNames</c>): in a query document a field's name is the only place a key can go.
    /// </summary>
    private static string MongoPath(string path, DocValue? key)
        => key is null ? DocTypeEmitter.Literal(path) : $"{Names}.Child({DocTypeEmitter.Literal(path)}, {key.Code})";

    /// <summary>Cosmos DB's path under <paramref name="root" />; with a key known at runtime, the key as a parameter of the query (<c>c["CustomFields"][@p0]</c>).</summary>
    private static string CosmosPath(DocCosmosText context, string path, string root, DocValue? key)
        => key is null
            ? DocCosmosText.Path(path, root)
            : DocCosmosText.Path(path, root) + "[" + context.Parameter($"global::Pragmatic.Persistence.Documents.Conversion.DocJson.WriteValue(w, {Names}.Key({key.Code}))") + "]";

    private static string Shown(string path, DocValue? key) => key is null ? path : path + ".<" + Show(key) + ">";

    private const string Names = "global::Pragmatic.Persistence.Documents.Conversion.DocFieldNames";
}

/// <summary>$and, $or, $nor over conditions: an array of documents, one per condition.</summary>
internal sealed class DocLogical(string op, List<DocCondition> items) : DocCondition
{
    public string Op { get; } = op;

    public List<DocCondition> Items { get; } = items;

    public override void Render(StringBuilder source, string indent)
    {
        source.AppendLine($"{indent}w.StartArray(\"{Op}\");");
        for (var i = 0; i < Items.Count; i++)
        {
            source.AppendLine($"{indent}w.StartDocument({i});");
            Items[i].Render(source, indent + "    ");
            source.AppendLine($"{indent}w.EndDocument();");
        }

        source.AppendLine($"{indent}w.EndArray();");
    }

    public override string Describe() => $"{{ {Op}: [{string.Join(", ", Items.Select(i => i.Describe()))}] }}";

    public override string RenderCosmos(DocCosmosText context, string root)
    {
        var parts = Items.Select(i => i.RenderCosmos(context, root)).ToList();
        return Op switch
        {
            "$and" => "(" + string.Join(" AND ", parts) + ")",
            "$or" => "(" + string.Join(" OR ", parts) + ")",
            _ => "NOT (" + string.Join(" OR ", parts) + ")", // $nor
        };
    }
}
