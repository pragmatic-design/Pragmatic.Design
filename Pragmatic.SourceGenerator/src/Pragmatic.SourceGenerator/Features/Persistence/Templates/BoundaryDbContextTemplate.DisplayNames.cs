using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

internal sealed partial class BoundaryDbContextTemplate
{
    /// <summary>
    ///     Maps the <c>DisplayName</c> member <c>[HasDisplayName]</c> generates as every localized column is mapped: the JSON text of the
    ///     <c>LocalizedString</c>, which the database writes (<c>DisplayNameInterceptor</c>) and never the application. The column is never null
    ///     (<c>SchemaMetadataTransform</c> gives it the default <c>'{}'</c>).
    /// </summary>
    /// <remarks>
    ///     Configured on the root of a hierarchy only, and for a <c>[ReadAccess]</c> entity too: without the conversion EF maps
    ///     <c>LocalizedString</c> as an entity of its own and rejects the model.
    /// </remarks>
    private void RenderDisplayNameConfiguration()
    {
        var roots = _model.Entities.Concat(_model.ReadAccessEntities)
            .Where(e => e is { HasDisplayName: true, BaseEntityFullTypeName: null })
            .GroupBy(e => e.FullTypeName).Select(g => g.First()).ToList();
        if (roots.Count == 0)
            return;

        AppendLine();
        Comment("Display names: composed in the database from the tenant's pattern ([HasDisplayName])");
        foreach (var entity in roots)
            AppendLine($"modelBuilder.Entity<{entity.FullTypeName}>().Property(e => e.DisplayName){LocalizedStringType.EfConversion}.IsRequired();");
    }
}
