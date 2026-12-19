using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange;

/// <summary>The names, routes and permissions of an entity's generated export and import (#1142), in one place for the templates and the models.</summary>
internal static class InterchangeNames
{
    public static string ExportAction(EntityMetadataModel entity) => NamingHelper.AppendSuffix("Export" + entity.TypeName, "Action");

    public static string ImportAction(EntityMetadataModel entity) => NamingHelper.AppendSuffix("Import" + entity.TypeName, "Action");

    public static string ReadImportAction(EntityMetadataModel entity) => NamingHelper.AppendSuffix("Read" + entity.TypeName + "Import", "Action");

    public static string ImportJob(EntityMetadataModel entity) => NamingHelper.AppendSuffix("Import" + entity.TypeName, "Job");

    /// <summary>The class that holds the key lookup an update import matches a row with, written by whichever engine persists the entity.</summary>
    public static string ImportKey(string entityTypeName) => NamingHelper.AppendSuffix(entityTypeName, "ImportKey");

    /// <summary><c>/api/{boundary}/{entities}</c>, as the recycle bin and the history route an entity.</summary>
    public static string Collection(EntityMetadataModel entity)
        => $"/api/{entity.BoundaryName!.ToLowerInvariant()}/{PermissionNaming.ToKebabCase(StringHelper.Pluralize(entity.TypeName))}";

    /// <summary>The key a column's header is translated under: <c>{entity}.{column}</c>, the entity camel-cased.</summary>
    public static string EntityKey(EntityMetadataModel entity) => char.ToLowerInvariant(entity.TypeName[0]) + entity.TypeName.Substring(1);

    /// <summary>The file name an export is served as: the entity's plural, kebab-cased.</summary>
    public static string FileName(EntityMetadataModel entity) => PermissionNaming.ToKebabCase(StringHelper.Pluralize(entity.TypeName));

    public static string Permission(EntityMetadataModel entity, string verb)
        => PermissionNaming.ValueForEntityMember(entity.BoundaryName!.ToLowerInvariant(), entity.TypeName, verb);

    public static string Qualified(EntityMetadataModel entity, string typeName)
        => string.IsNullOrEmpty(entity.Namespace) ? $"global::{typeName}" : $"global::{entity.Namespace}.{typeName}";

    /// <summary>Whether <paramref name="entity" /> can carry a generated route: an entity of a boundary, declared here, with no base entity.</summary>
    public static bool Routable(EntityMetadataModel? entity)
        => entity is { IsValid: true, IsFromReference: false, BaseEntityFullTypeName: null }
           && !string.IsNullOrEmpty(entity.BoundaryName) && !string.IsNullOrEmpty(entity.BoundaryTypeFullName);
}
