using Pragmatic.Persistence.Sql;
using Pragmatic.Persistence.Sql.Schema;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

/// <summary>
///     A key known only at runtime into a JSON column: <c>x.Doc.RootElement.GetProperty(k)…</c> ending in a typed getter on a
///     <c>JsonDocument</c> column (<c>[Convert&lt;SqlJsonDocument&gt;]</c>), and the indexer and <c>ContainsKey</c> of a dictionary mapped to
///     JSON (<c>[Convert&lt;SqlJson&lt;Dictionary&lt;string, T&gt;, …&gt;&gt;]</c>). A leading run of constant keys that are plain names is the
///     literal member path the typed path renders; every other key is a value, compared by equality. The text comes from
///     <see cref="SqlCatalog.JsonKeyWalk" />, which the runtime path renders through too. A missing key is NULL.
/// </summary>
internal sealed partial class LambdaTranslator
{
    private const string JsonElementType = "System.Text.Json.JsonElement";

    private const string JsonDocumentConverter = "global::Pragmatic.Persistence.Sql.Conversion.SqlJsonDocument";

    private const string JsonKeyReadsType = "Pragmatic.Persistence.Expressions.JsonKeyReads";

    /// <summary>True for a column holding JSON (<c>SqlJson</c> or <c>SqlJsonDocument</c>): a shaped read lets a client address a key in it.</summary>
    internal static bool IsJsonColumn(ColumnModel? column) => column is not null
        && (IsJsonConverter(column.Converter) || column.Converter == JsonDocumentConverter || column.Converter == "global::" + EntityModel.CustomFieldValuesConverter);

    /// <summary>The getters that end a key's walk, each typed as the getter returns: the value's kind and its cast.</summary>
    private static readonly HashSet<string> JsonGetters = ["GetString", "GetInt32", "GetInt64", "GetDecimal", "GetDouble", "GetBoolean", "GetDateTime", "GetDateTimeOffset", "GetGuid"];

    /// <summary>
    ///     A getter on a <c>JsonElement</c> reached by <c>GetProperty</c> from a document column's <c>RootElement</c>, or a dictionary column's
    ///     <c>ContainsKey</c>: true when the invocation is one, with the text (null and <see cref="Error" /> set when it cannot be translated).
    /// </summary>
    private bool TryJsonKey(InvocationExpressionSyntax invocation, IMethodSymbol method, string path, out string? text)
    {
        text = null;
        // JsonKeyReads.Text/Number/Boolean(x.Column, key, path), a custom field's read (#1135): the key is what this engine walks by.
        if (method.IsStatic && method.ContainingType.ToDisplayString() == JsonKeyReadsType && invocation.ArgumentList.Arguments.Count == 3
            && Strip(invocation.ArgumentList.Arguments[0].Expression) is MemberAccessExpressionSyntax values && IsOnParameter(values))
        {
            text = JsonKeyWalk(values, $"Captured.Argument({path}, 0)", [(invocation.ArgumentList.Arguments[1].Expression, $"Captured.Argument({path}, 1)")], JsonKind(method.ReturnType),
                invocation, document: false);
            return true;
        }

        if (invocation.Expression is not MemberAccessExpressionSyntax { Expression: var receiver })
            return false;

        if (method.Name == "ContainsKey" && invocation.ArgumentList.Arguments.Count == 1 && IsStringKeyedDictionary(method.ContainingType)
            && Strip(receiver) is MemberAccessExpressionSyntax dictionary && IsOnParameter(dictionary))
        {
            text = JsonKeyWalk(dictionary, $"Captured.Target({path})", [(invocation.ArgumentList.Arguments[0].Expression, $"Captured.Argument({path}, 0)")], null, invocation, document: false);
            return true;
        }

        if (method.ContainingType.ToDisplayString() != JsonElementType || method.Parameters.Length != 0)
            return false;
        var keys = new List<(ExpressionSyntax Key, string Path)>();
        var at = Strip(receiver);
        var atPath = $"Captured.Target({path})";
        while (at is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetProperty", Expression: var parent } } step && step.ArgumentList.Arguments.Count == 1
               && _model.GetSymbolInfo(step).Symbol is IMethodSymbol { Parameters.Length: 1 } getProperty && getProperty.Parameters[0].Type.SpecialType == SpecialType.System_String
               && getProperty.ContainingType.ToDisplayString() == JsonElementType)
        {
            keys.Insert(0, (step.ArgumentList.Arguments[0].Expression, $"Captured.Argument({atPath}, 0)"));
            atPath = $"Captured.Target({atPath})";
            at = Strip(parent);
        }

        if (keys.Count == 0 || at is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "RootElement", Expression: var document } || Strip(document) is not MemberAccessExpressionSyntax column
            || !IsOnParameter(column) || _model.GetTypeInfo(column).Type?.ToDisplayString() != "System.Text.Json.JsonDocument")
            return false;
        text = JsonGetters.Contains(method.Name)
            ? JsonKeyWalk(column, $"Captured.Target({atPath})", keys, JsonKind(method.ReturnType), invocation, document: true)
            : Fail(invocation, $"JsonElement.{method.Name} is not translated; end the walk with one of {string.Join(", ", JsonGetters)}");
        return true;
    }

    /// <summary><c>d.Labels[k]</c> on a dictionary column mapped to JSON: the value at the key, of the dictionary's value kind; null (no error) when the access is not one.</summary>
    private string? JsonDictionaryItem(ElementAccessExpressionSyntax access, string path, out bool matched)
    {
        matched = false;
        if (access.ArgumentList.Arguments.Count != 1 || _model.GetSymbolInfo(access).Symbol is not IPropertySymbol { IsIndexer: true } indexer || !IsStringKeyedDictionary(indexer.ContainingType)
            || Strip(access.Expression) is not MemberAccessExpressionSyntax dictionary || !IsOnParameter(dictionary))
            return null;
        matched = true;
        return JsonKeyWalk(dictionary, $"Captured.Target({path})", [(access.ArgumentList.Arguments[0].Expression, $"Captured.Argument({path}, 0)")], JsonKind(indexer.Type), access, document: false);
    }

    private static bool IsStringKeyedDictionary(INamedTypeSymbol? type)
    {
        if (type is not { TypeArguments.Length: 2 } || type.TypeArguments[0].SpecialType != SpecialType.System_String)
            return false;
        var definition = type.OriginalDefinition.ToDisplayString();
        return definition is "System.Collections.Generic.Dictionary<TKey, TValue>" or "System.Collections.Generic.IDictionary<TKey, TValue>" or "System.Collections.Generic.IReadOnlyDictionary<TKey, TValue>";
    }

    /// <summary>
    ///     The walk from the column <paramref name="column" /> through <paramref name="keys" />, as one piece per dialect: the value at the last of a
    ///     <paramref name="kind" />, or its presence when the kind is null. <paramref name="document" /> says which column the receiver must be: a
    ///     <c>JsonDocument</c> one, or one mapped to JSON by <c>SqlJson</c>.
    /// </summary>
    private string? JsonKeyWalk(MemberAccessExpressionSyntax column, string columnPath, List<(ExpressionSyntax Key, string Path)> keys, string? kind, SyntaxNode where, bool document)
    {
        var json = Translate(column, columnPath, asPredicate: false);
        if (json is null)
            return null;
        if (LastColumn is not { } model || (document ? model.Converter != JsonDocumentConverter : !IsJsonConverter(model.Converter) && model.Converter != "global::" + EntityModel.CustomFieldValuesConverter))
            return Fail(where, document
                ? $"'{column}' is not a column read as a JsonDocument ([Convert<SqlJsonDocument>]): a key is read from a JSON column of the row"
                : $"'{column}' is not a column mapped to JSON ([Convert<SqlJson<…>>]): a dictionary's key is read from a JSON column of the row");

        var names = new List<string>();
        var last = kind is null ? keys.Count - 1 : keys.Count; // a presence test names its last key as a key
        while (names.Count < last && LiteralKey(keys[names.Count].Key) is { } name)
            names.Add(name);
        var rendered = new List<string>();
        var converted = _convertedColumn;
        _convertedColumn = null; // a key is text, whatever the comparison around it compares
        for (var i = names.Count; i < keys.Count; i++)
        {
            var key = LiteralKey(keys[i].Key) is { } plain ? "'" + plain + "'" : Translate(Strip(keys[i].Key), keys[i].Path, asPredicate: false);
            if (key is null)
            {
                _convertedColumn = converted;
                return null;
            }

            rendered.Add(key);
        }

        _convertedColumn = converted;
        var texts = new string[5];
        foreach (var dialect in SqlDialects.All)
            texts[(int)dialect] = SqlCatalog.JsonKeyWalk(dialect, json, names, rendered, kind);
        DialectPieces.Add(new DialectPiece(texts[(int)SqlDialect.Sqlite], texts[(int)SqlDialect.PostgreSql], texts[(int)SqlDialect.SqlServer], texts[(int)SqlDialect.MySql], texts[(int)SqlDialect.Oracle]));
        LastColumn = null; // a value of the getter's type, not the column it was read from
        return "{d" + (DialectPieces.Count - 1) + "}";
    }

    /// <summary>A key that is a constant plain name: part of a literal JSON path, as a member's name is; null for any other key.</summary>
    private string? LiteralKey(ExpressionSyntax key)
        => _model.GetConstantValue(Strip(key)) is { HasValue: true, Value: string name } && SqlCatalog.IsPlainJsonName(name) ? name : null;
}
