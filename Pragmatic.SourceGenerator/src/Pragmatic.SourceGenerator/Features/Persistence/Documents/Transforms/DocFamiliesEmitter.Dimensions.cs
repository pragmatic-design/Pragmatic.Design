using System.Collections.Generic;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

internal static partial class DocFamiliesEmitter
{
    /// <summary>
    ///     The entity's <c>[VisibleBy]</c> dimensions, a permission family each as the Sql engine's (<c>EntityModel.FamilyPredicate</c>), lifted by the
    ///     entity's view-all: the field among the caller's ids of the dimension (<c>IDocFilters.DimensionIds</c>), a document with no value everyone's.
    ///     MongoDB <c>$in</c> (with <c>null</c>, which also matches a missing field); Cosmos DB <c>ARRAY_CONTAINS</c> over a parameter <c>@__vN_</c>.
    /// </summary>
    private static IEnumerable<string> Dimensions(DocModel model, string type)
    {
        var bypass = PragmaticPermissions.ViewAll(model.Type);
        var index = 0;
        foreach (var dimension in EntityTransform.GetVisibleBy(model.Type))
        {
            if (model.Field(dimension.Property) is not { } member)
                continue;
            var field = DocTypeEmitter.Literal(member.Name);
            var path = DocCosmosText.Path(member.Name, "c");
            var parameter = $"@__v{index++}_";
            // The caller's ids, typed by the dimension's key: none without a caller's visibility (the engine's default answers an empty object[]).
            var ids = $"(f?.DimensionIds({DocTypeEmitter.Literal(dimension.DimensionName)}) as {dimension.Key}[] ?? global::System.Array.Empty<{dimension.Key}>())";
            var among = $"w.StartDocument({field}); {Runtime}.Conversion.DocValues.WriteArray(w, \"$in\", {ids}, {Runtime}.Conversion.DocValues.Write); w.EndDocument();";
            var mongo = dimension.IsNullable
                ? $"w.StartArray(\"$or\"); w.StartDocument(0); w.WriteNull({field}); w.EndDocument(); w.StartDocument(1); {among} w.EndDocument(); w.EndArray();"
                : among;
            var cosmos = dimension.IsNullable
                ? $"(NOT IS_DEFINED({path}) OR IS_NULL({path}) OR ARRAY_CONTAINS({parameter}, {path}))"
                : $"ARRAY_CONTAINS({parameter}, {path})";
            var parameters = $"w.WriteStartObject(); w.WriteString(\"name\", \"{parameter}\"); w.WritePropertyName(\"value\"); "
                             + $"{Runtime}.Conversion.DocJson.WriteArray(w, {ids}, {Runtime}.Conversion.DocJson.WriteValue); w.WriteEndObject();";
            var slot = $"new {Runtime}.Filters.DocFilterSlot(typeof({type}), {Runtime}.Filters.DocFilterFamily.Permission, null, {DocTypeEmitter.Literal(dimension.FilterName)}, {DocTypeEmitter.Literal(bypass)})";
            yield return $"new {Runtime}.Filters.DocFamily({slot}, static (w, f) => {{ {mongo} }}, {DocTypeEmitter.Literal(cosmos)}, static (w, f) => {{ {parameters} }})";
        }
    }
}
