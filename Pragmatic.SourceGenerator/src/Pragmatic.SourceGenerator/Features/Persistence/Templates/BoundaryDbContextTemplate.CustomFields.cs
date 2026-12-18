using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class BoundaryDbContextTemplate
{
    private const string CustomFieldConverters = "global::Pragmatic.Persistence.EFCore.Converters";

    /// <summary>
    ///     Maps the <c>CustomFields</c> member <c>[HasCustomFields]</c> generates: the JSON text both engines write, compared by content so a
    ///     change made on the tracked instance is saved, in <c>jsonb</c> on PostgreSQL where a runtime key is read with
    ///     <c>jsonb_extract_path_text</c>. The column is never null (<c>SchemaMetadataTransform</c> gives it the default <c>'{}'</c>).
    /// </summary>
    /// <remarks>
    ///     Configured on the root of a hierarchy only: the derived types inherit the member and its mapping. A <c>[ReadAccess]</c> entity
    ///     is configured too: without its conversion EF maps <c>CustomFieldValues</c> as an entity of its own and rejects the model.
    /// </remarks>
    private void RenderCustomFieldsConfiguration()
    {
        var roots = _model.Entities.Concat(_model.ReadAccessEntities)
            .Where(e => e is { HasCustomFields: true, BaseEntityFullTypeName: null })
            .GroupBy(e => e.FullTypeName).Select(g => g.First()).ToList();
        if (roots.Count == 0)
            return;

        AppendLine();
        Comment("Custom field values: one JSON object per row, keyed by field id ([HasCustomFields])");
        var columnType = _model.EfCoreProvider == EfCoreProvider.PostgreSql ? ".HasColumnType(\"jsonb\")" : "";
        foreach (var entity in roots)
            AppendLine(
                $"modelBuilder.Entity<{entity.FullTypeName}>().Property(e => e.CustomFields)" +
                $".HasConversion(new {CustomFieldConverters}.CustomFieldValuesConverter(), new {CustomFieldConverters}.CustomFieldValuesComparer())" +
                $".IsRequired(){columnType};");

        // The reads a grid filters and sorts a field by (JsonKeyReads, #1135), translated for the provider the context runs on.
        AppendLine("global::Pragmatic.Persistence.EFCore.CustomFields.CustomFieldDbFunctions.HasCustomFieldFunctions(modelBuilder, Database.ProviderName);");
    }
}
