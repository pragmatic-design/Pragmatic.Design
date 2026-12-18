using System.Linq.Expressions;
using System.Text.Json;
using Pragmatic.Persistence.Expressions;

namespace Pragmatic.Persistence.Sql.Dynamic;

/// <summary>
///     The runtime twin of the generator's JSON keys: a key known only at runtime into a JSON column of the root entity.
///     <c>x.Doc.RootElement.GetProperty(k)…</c> ending in a typed getter on a <see cref="JsonDocument" /> column, and the indexer and
///     <c>ContainsKey</c> of a dictionary mapped to JSON, and the reads of <see cref="JsonKeyReads" /> on a column of the row. A leading run of constant keys that are plain names is the literal member path the
///     typed path renders; every other key is a parameter, matched by equality. A missing key is NULL.
/// </summary>
internal sealed partial class ExpressionTranslator
{
    /// <summary>The <see cref="JsonElement" /> getters that end a key's walk, each typed as the getter returns: the value's kind and its cast.</summary>
    private static readonly HashSet<string> JsonGetters = ["GetString", "GetInt32", "GetInt64", "GetDecimal", "GetDouble", "GetBoolean", "GetDateTime", "GetDateTimeOffset", "GetGuid"];

    /// <summary>A key into a JSON column (a document's <c>GetProperty</c> chain ending in a getter, a dictionary's indexer or <c>ContainsKey</c>); null when the call is not one.</summary>
    private string? JsonKey(MethodCallExpression call)
    {
        var method = call.Method;
        if (method.DeclaringType == typeof(JsonElement) && call.Arguments.Count == 0 && call.Object is { } element)
        {
            var keys = new List<Expression>();
            var at = Strip(element);
            while (at is MethodCallExpression { Method.Name: "GetProperty", Arguments.Count: 1, Object: { } parent } step && step.Method.DeclaringType == typeof(JsonElement) && step.Arguments[0].Type == typeof(string))
            {
                keys.Insert(0, step.Arguments[0]);
                at = Strip(parent);
            }

            if (keys.Count == 0 || at is not MemberExpression { Member.Name: nameof(JsonDocument.RootElement), Expression: { } document } || Strip(document) is not MemberExpression column
                || column.Type != typeof(JsonDocument) || RootColumn(column) is not { } json)
                return null;
            if (!JsonGetters.Contains(method.Name))
                throw Unsupported(call, $"JsonElement.{method.Name} is not translated; end the walk with one of {string.Join(", ", JsonGetters)}");
            return JsonKeyWalk(json, keys, JsonKind(call.Type), call);
        }

        // JsonKeyReads.Text/Number/Boolean(x.Column, key, path): the key is what this engine walks by; the path is the other engines' locator.
        if (method.DeclaringType == typeof(JsonKeyReads) && call.Arguments.Count == 3 && Strip(call.Arguments[0]) is MemberExpression keyed
            && RootColumn(keyed) is { } keyedJson)
            return JsonKeyWalk(keyedJson, [call.Arguments[1]], JsonKind(call.Type), call);

        if (call.Object is { } receiver && Strip(receiver) is MemberExpression map && call.Arguments.Count == 1 && IsStringKeyedDictionary(method.DeclaringType)
            && method.Name is "get_Item" or "ContainsKey" && RootColumn(map) is { } dictionary && _map.Column(map.Member.Name) is { IsJson: true })
            return JsonKeyWalk(dictionary, [call.Arguments[0]], method.Name == "ContainsKey" ? null : JsonKind(call.Type), call);
        return null;
    }

    /// <summary>The column of a member of the root row itself (<c>x.Doc</c>), as the statement names it; null for anything deeper.</summary>
    private string? RootColumn(MemberExpression member)
    {
        if (Strip(member.Expression!) != _parameter || _jsonElement is not null || _map.Column(member.Member.Name) is not { } column)
            return null;
        return $"{_alias}.\"{column.Column}\"";
    }

    private static bool IsStringKeyedDictionary(Type? type)
    {
        if (type is not { IsGenericType: true } || type.GenericTypeArguments is not [var key, _] || key != typeof(string))
            return false;
        var definition = type.GetGenericTypeDefinition();
        return definition == typeof(Dictionary<,>) || definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>);
    }

    /// <summary>
    ///     The walk from <paramref name="json" /> through <paramref name="keys" />: the value at the last of a <paramref name="kind" />, or its
    ///     presence when the kind is null (<see cref="SqlCatalog.JsonKeyWalk" />, which the generator renders through too).
    /// </summary>
    private string JsonKeyWalk(string json, List<Expression> keys, string? kind, Expression call)
    {
        var path = new List<string>();
        var last = kind is null ? keys.Count - 1 : keys.Count; // a presence test names its last key as a key
        while (path.Count < last && LiteralKey(keys[path.Count]) is { } name)
            path.Add(name);
        var rendered = new List<string>();
        for (var i = path.Count; i < keys.Count; i++)
            rendered.Add(KeyArgument(keys[i]));
        var text = SqlCatalog.JsonKeyWalk(_dialect, json, path, rendered, kind);
        LastColumn = null; // a value of the getter's type, not the column it was read from
        return text;
    }

    /// <summary>A key that is a constant plain name: part of a literal JSON path, as a member's name is; null for any other key.</summary>
    private static string? LiteralKey(Expression key) => Strip(key) is ConstantExpression { Value: string name } && SqlCatalog.IsPlainJsonName(name) ? name : null;

    /// <summary>A key as the statement compares it: a constant plain name as a text literal, anything else as a parameter.</summary>
    private string KeyArgument(Expression key)
        => LiteralKey(key) is { } name ? "'" + name + "'" : Parameter(_capture(key, SqlCaptureKind.Value, "", "", null), SqlParamKind.String);
}
