using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Pragmatic.Client.SourceGenerator.Templates;
using Pragmatic.SourceGen;

namespace Pragmatic.Client.SourceGenerator;

/// <summary>
///     Builds the JSON metadata model for a generated client, from the DTOs the generator itself emits.
/// </summary>
/// <remarks>
///     <para>
///         The client cannot declare a <c>[JsonSerializable]</c> context: that attribute is read by
///         System.Text.Json's own source generator, which never sees another generator's output — tried,
///         and the partial class was left unimplemented. So the metadata is written out longhand, by the
///         same template the module generator uses, from the same manifest this generator already reads
///         to produce the DTOs.
///     </para>
///     <para>
///         Everything here is decided from type <em>text</em>, because that is all a manifest carries.
///         A type it cannot place is left out rather than guessed at: the context then has no entry for
///         it and the failure is a clear exception, not a payload with missing fields.
///     </para>
/// </remarks>
internal static class ClientJsonContextBuilder
{
    /// <summary>One DTO the client generated: its name and the properties it declares.</summary>
    internal sealed record Dto(string Name, IReadOnlyList<ClientDtoProperty> Properties);

    /// <summary>
    ///     The model covering every DTO, plus the closed <c>PagedResult&lt;T&gt;</c> the endpoints return.
    /// </summary>
    /// <param name="ns">The client's namespace.</param>
    /// <param name="dtos">The DTOs the generator emitted.</param>
    /// <param name="pagedItemTypes">Item types of paged responses, for the closed PagedResult entries.</param>
    /// <param name="wireTypes">
    ///     What the endpoints actually send and read. Not derivable from the DTOs alone: an endpoint
    ///     returning <c>XDto[]</c> needs a collection entry that no DTO property mentions — the first
    ///     version missed exactly that and the client threw "jsonTypeInfo cannot be null" at run time.
    /// </param>
    /// <param name="enums">
    ///     The enums the client generated, by simple name. Without them an enum property had no entry and reading any DTO
    ///     that carries one threw <c>NotSupportedException</c>.
    /// </param>
    public static JsonContextModel Build(
        string ns,
        IReadOnlyList<Dto> dtos,
        IEnumerable<string> pagedItemTypes,
        IEnumerable<string> wireTypes,
        IReadOnlyCollection<string> enums)
    {
        var objects = new Dictionary<string, JsonObjectModel>(System.StringComparer.Ordinal);
        var leaves = new Dictionary<string, JsonLeafModel>(System.StringComparer.Ordinal);
        var collections = new Dictionary<string, JsonCollectionModel>(System.StringComparer.Ordinal);

        foreach (var dto in dtos)
        {
            var typeExpr = $"global::{ns}.{dto.Name}";
            var properties = ImmutableArray.CreateBuilder<JsonPropertyModel>();

            foreach (var property in dto.Properties)
            {
                var propertyType = Qualify(ns, property.Type, dtos, enums);
                Register(propertyType, leaves, collections, ns, dtos, enums);

                properties.Add(new JsonPropertyModel(
                    property.Name,
                    // The server writes the name its policy gives it; the client reads under that name.
                    JsonWireNames.CamelCase(property.Name),
                    propertyType,
                    IsValueType: IsValueTypeName(property.Type, enums),
                    IsInitOnly: true,
                    DeclaringTypeExpr: typeExpr));
            }

            if (properties.Count == 0)
                continue;

            objects[typeExpr] = new JsonObjectModel(typeExpr, Token(typeExpr), properties.ToImmutable());
        }

        foreach (var item in pagedItemTypes.Distinct(System.StringComparer.Ordinal))
            AddPagedResult(ns, item, dtos, enums, objects, leaves, collections);

        foreach (var wire in wireTypes.Distinct(System.StringComparer.Ordinal))
            Register(Qualify(ns, wire, dtos, enums), leaves, collections, ns, dtos, enums);

        return new JsonContextModel(
            Namespace: ns,
            Objects: objects.Values.OrderBy(static o => o.TypeExpr, System.StringComparer.Ordinal).ToImmutableArray(),
            Leaves: leaves.Values.OrderBy(static l => l.TypeExpr, System.StringComparer.Ordinal).ToImmutableArray(),
            Collections: collections.Values.OrderBy(static c => c.TypeExpr, System.StringComparer.Ordinal).ToImmutableArray());
    }

    /// <summary>
    ///     <c>PagedResult&lt;T&gt;</c> is one generic class in the generated client, so the context needs
    ///     an entry per closed instantiation the endpoints actually return.
    /// </summary>
    private static void AddPagedResult(
        string ns,
        string itemType,
        IReadOnlyList<Dto> dtos,
        IReadOnlyCollection<string> enums,
        Dictionary<string, JsonObjectModel> objects,
        Dictionary<string, JsonLeafModel> leaves,
        Dictionary<string, JsonCollectionModel> collections)
    {
        var item = Qualify(ns, itemType, dtos, enums);
        var typeExpr = $"global::{ns}.PagedResult<{item}>";
        var arrayExpr = $"{item}[]";

        Register(arrayExpr, leaves, collections, ns, dtos, enums);
        Register("int", leaves, collections, ns, dtos, enums);

        objects[typeExpr] = new JsonObjectModel(typeExpr, Token(typeExpr),
        [
            new JsonPropertyModel("Items", "items", arrayExpr, false, false, typeExpr),
            new JsonPropertyModel("TotalCount", "totalCount", "int", true, false, typeExpr),
            new JsonPropertyModel("Page", "page", "int", true, false, typeExpr),
            new JsonPropertyModel("PageSize", "pageSize", "int", true, false, typeExpr),
        ]);
    }

    /// <summary>Records the leaf or collection entries a property type needs.</summary>
    private static void Register(
        string typeExpr,
        Dictionary<string, JsonLeafModel> leaves,
        Dictionary<string, JsonCollectionModel> collections,
        string ns,
        IReadOnlyList<Dto> dtos,
        IReadOnlyCollection<string> enums)
    {
        if (leaves.ContainsKey(typeExpr) || collections.ContainsKey(typeExpr))
            return;

        if (ElementOf(typeExpr) is { } element)
        {
            var qualified = Qualify(ns, element, dtos, enums);
            collections[typeExpr] = new JsonCollectionModel(typeExpr,
                "global::System.Text.Json.Serialization.Metadata.JsonMetadataServices.CreateArrayInfo<" +
                $"{qualified}>(options, new global::System.Text.Json.Serialization.Metadata.JsonCollectionInfoValues<{typeExpr}>())");

            Register(qualified, leaves, collections, ns, dtos, enums);
            return;
        }

        if (typeExpr.EndsWith("?", System.StringComparison.Ordinal))
        {
            var underlying = typeExpr.Substring(0, typeExpr.Length - 1);
            if (LeafConverter(underlying) is not null || EnumOf(underlying, ns, enums) is not null)
            {
                leaves[typeExpr] = new JsonLeafModel(typeExpr,
                    "global::System.Text.Json.Serialization.Metadata.JsonMetadataServices.GetNullableConverter<" +
                    $"{underlying}>(options)");
                Register(underlying, leaves, collections, ns, dtos, enums);
            }

            return;
        }

        if (LeafConverter(typeExpr) is { } converter)
            leaves[typeExpr] = new JsonLeafModel(typeExpr, converter);
        else if (EnumOf(typeExpr, ns, enums) is not null)
            // By name, as the server writes it: a generated host registers the string-enum converter, so a number here
            // would be refused on the way in and fail to read on the way out. JsonStringEnumConverter<T> is the AOT-safe
            // form, and it honours [JsonStringEnumMemberName], which is how an option set's key travels.
            leaves[typeExpr] = new JsonLeafModel(typeExpr,
                $"new global::System.Text.Json.Serialization.JsonStringEnumConverter<{typeExpr}>().CreateConverter(typeof({typeExpr}), options)");
    }

    /// <summary>The enum <paramref name="typeExpr" /> names, qualified in the client namespace, or <c>null</c>.</summary>
    private static string? EnumOf(string typeExpr, string ns, IReadOnlyCollection<string> enums)
    {
        var prefix = $"global::{ns}.";
        return typeExpr.StartsWith(prefix, System.StringComparison.Ordinal)
               && enums.Contains(typeExpr.Substring(prefix.Length))
            ? typeExpr
            : null;
    }

    /// <summary>The element type of an array or list expression, or <c>null</c>.</summary>
    private static string? ElementOf(string typeExpr)
    {
        var bare = typeExpr.TrimEnd('?');
        if (bare.EndsWith("[]", System.StringComparison.Ordinal))
            return bare.Substring(0, bare.Length - 2);

        foreach (var wrapper in new[] { "List<", "IReadOnlyList<", "IList<", "ICollection<", "IEnumerable<" })
        {
            var open = bare.IndexOf(wrapper, System.StringComparison.Ordinal);
            if (open >= 0 && bare.EndsWith(">", System.StringComparison.Ordinal))
                return bare.Substring(open + wrapper.Length, bare.Length - open - wrapper.Length - 1);
        }

        return null;
    }

    /// <summary>
    ///     The <c>JsonMetadataServices</c> converter for a scalar, mirroring what the symbol-driven
    ///     extractor picks. Enums go to the shared helper, never to the numeric converter — baking that
    ///     in would change the wire format the moment a host registers the string one.
    /// </summary>
    private static string? LeafConverter(string typeExpr)
    {
        var name = typeExpr.TrimEnd('?');
        if (name.StartsWith("global::", System.StringComparison.Ordinal))
            name = name.Substring(8);

        var lastDot = name.LastIndexOf('.');
        if (lastDot >= 0)
            name = name.Substring(lastDot + 1);

        var converter = name switch
        {
            "string" or "String" => "StringConverter",
            "bool" or "Boolean" => "BooleanConverter",
            "int" or "Int32" => "Int32Converter",
            "long" or "Int64" => "Int64Converter",
            "short" or "Int16" => "Int16Converter",
            "byte" or "Byte" => "ByteConverter",
            "sbyte" or "SByte" => "SByteConverter",
            "uint" or "UInt32" => "UInt32Converter",
            "ulong" or "UInt64" => "UInt64Converter",
            "ushort" or "UInt16" => "UInt16Converter",
            "double" or "Double" => "DoubleConverter",
            "float" or "Single" => "SingleConverter",
            "decimal" or "Decimal" => "DecimalConverter",
            "char" or "Char" => "CharConverter",
            "Guid" => "GuidConverter",
            "DateTime" => "DateTimeConverter",
            "DateTimeOffset" => "DateTimeOffsetConverter",
            "TimeSpan" => "TimeSpanConverter",
            "JsonElement" => "JsonElementConverter",
            _ => null,
        };

        return converter is null
            ? null
            : $"global::System.Text.Json.Serialization.Metadata.JsonMetadataServices.{converter}";
    }

    /// <summary>
    ///     Qualifies a bare DTO name with the client namespace, and drops the nullable annotation from
    ///     reference types.
    /// </summary>
    /// <remarks>
    ///     <c>typeof(string?)</c> does not compile — the annotation is not part of the type. On a value
    ///     type it is: <c>int?</c> is <c>Nullable&lt;int&gt;</c>, a different type with its own metadata,
    ///     so there it stays.
    /// </remarks>
    private static string Qualify(string ns, string typeName, IReadOnlyList<Dto> dtos, IReadOnlyCollection<string> enums)
    {
        var nullable = typeName.EndsWith("?", System.StringComparison.Ordinal);
        var bare = nullable ? typeName.Substring(0, typeName.Length - 1) : typeName;
        var keepAnnotation = nullable && IsValueTypeName(bare, enums);

        if (bare.StartsWith("global::", System.StringComparison.Ordinal) || ElementOf(bare) is not null)
            return keepAnnotation ? bare + "?" : bare;

        if (dtos.Any(d => string.Equals(d.Name, bare, System.StringComparison.Ordinal)))
            return $"global::{ns}.{bare}";

        // An enum is a value type: its annotation makes Nullable<T>, a type of its own with its own entry.
        if (enums.Contains(bare))
            return $"global::{ns}.{bare}" + (nullable ? "?" : "");

        return keepAnnotation ? bare + "?" : bare;
    }

    private static bool IsValueTypeName(string typeName, IReadOnlyCollection<string> enums)
        => enums.Contains(typeName)
           || (LeafConverter(typeName) is { } converter && !converter.EndsWith("StringConverter", System.StringComparison.Ordinal));

    /// <summary>
    ///     The method-name token for a type expression.
    /// </summary>
    /// <remarks>
    ///     Every <c>global::</c> is dropped, not just a leading one: a closed generic carries them on its
    ///     arguments too, and the first version produced
    ///     <c>Create_…_PagedResult_global::Showcase_…</c> — a method name with a scope operator in it.
    /// </remarks>
    private static string Token(string typeExpr)
        => typeExpr
            .Replace("global::", "")
            .Replace('.', '_').Replace('+', '_').Replace('<', '_').Replace('>', '_')
            .Replace(',', '_').Replace(' ', '_').Replace("[]", "Array").Replace('?', '_');
}
