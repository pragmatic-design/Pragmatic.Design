using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Documents.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Documents.Transforms;

/// <summary>
///     The schema of the Pragmatic entities the documents engine serves, per boundary (<see cref="Templates.DocSchemaTemplate" />): each collection's
///     indexes as the Sql engine's schema declares them for the same entity (<c>[Unique]</c>, the tenant's scope first and the live documents only
///     under a soft delete; then IsDeleted, OwnerId, TenantId and each reference's key, named <c>IX_{collection}_{fields}</c>), its partition key path
///     on Cosmos DB, and the composite index each declared query's default ordering needs there (two keys or more). Pragmatic has no
///     <c>[Indexed]</c>: the indexes are the ones its EF schema derives.
/// </summary>
internal static class PragmaticDocSchema
{
    /// <summary>One model per boundary; none without the runtime's <c>DocSchema</c>.</summary>
    public static List<DocSchemaModel> For(Compilation compilation, List<INamedTypeSymbol> entities, Dictionary<string, DocModel> models, List<PragmaticQuery> queries)
    {
        var schemas = new List<DocSchemaModel>();
        if (compilation.GetTypeByMetadataName("Pragmatic.Persistence.Documents.Schema.DocSchema") is null)
            return schemas;
        // By name, not by symbol: a trait's child the engine persists comes from the compilation with the shape, its boundary with it
        // (SqlInterceptorGenerator.ShapeDeclaredEntities), and is described with the boundary's other entities all the same.
        foreach (var group in entities.Where(e => models.ContainsKey(e.ToDisplayString()))
                     .GroupBy(e => PragmaticPermissions.BoundaryOf(e)?.ToDisplayString() ?? "", StringComparer.Ordinal)
                     .OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var boundary = PragmaticPermissions.BoundaryOf(group.First()) as INamedTypeSymbol;
            if (boundary is not null && boundary.ContainingAssembly?.Name != compilation.Assembly.Name)
                continue; // a boundary of a referenced assembly describes its schema there
            var name = boundary is null ? "DefaultDocSchema" : boundary.Name + "DocSchema";
            var first = group.OrderBy(e => e.Name, StringComparer.Ordinal).First();
            var ns = boundary is not null
                ? boundary.ContainingNamespace.IsGlobalNamespace ? "" : boundary.ContainingNamespace.ToDisplayString()
                : RootNamespace(first.ContainingNamespace.IsGlobalNamespace ? compilation.AssemblyName ?? "" : first.ContainingNamespace.ToDisplayString());
            // A hierarchy is its root's collection (#539): a derived type adds none of its own.
            var collections = group.Where(e => models[e.ToDisplayString()].Inheritance is not { IsRoot: false })
                .OrderBy(e => models[e.ToDisplayString()].Collection, StringComparer.Ordinal)
                .Select(e => CollectionText(e, models[e.ToDisplayString()], queries.Where(q => SymbolEqualityComparer.Default.Equals(q.Entity, e))))
                .ToList();
            // [EnableEventOutbox]: the outbox's collection, as Pragmatic.Events.Engines describes it, beside the boundary's own.
            if (boundary is not null && PragmaticRegistration.EnablesEventOutbox(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineEventOutbox) is not null)
                collections.Add("global::Pragmatic.Events.Engines.Documents.EventOutboxDocument.Schema");
            // [EnableOutbox]: the Messaging outbox's collection, as Pragmatic.Messaging.Engines describes it.
            if (boundary is not null && PragmaticRegistration.EnablesMessagingOutbox(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineMessagingOutbox) is not null)
                collections.Add("global::Pragmatic.Messaging.Engines.Documents.OutboxMessageDocument.Schema");
            // [EnableSagaPersistence]: the saga instances' and steps' collections, as Pragmatic.Messaging.Engines describes them.
            if (boundary is not null && PragmaticRegistration.EnablesSagaPersistence(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineSagaStore) is not null)
            {
                collections.Add("global::Pragmatic.Messaging.Engines.Documents.SagaInstanceDocument.Schema");
                collections.Add("global::Pragmatic.Messaging.Engines.Documents.SagaStepDocument.Schema");
            }

            // [StoresNotifications]: the notification records' collection, as Pragmatic.Notifications.Engines describes it.
            if (boundary is not null && PragmaticRegistration.StoresNotifications(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineNotificationStore) is not null)
                collections.Add("global::Pragmatic.Notifications.Engines.Documents.NotificationDocument.Schema");
            // [EnableUserData]: the users' profile data's collection, as Pragmatic.Persistence.UserData.Engines describes it.
            if (boundary is not null && PragmaticRegistration.EnablesUserData(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineUserDataDocument) is not null)
                collections.Add("global::Pragmatic.Persistence.UserData.Engines.Documents.UserDataDocument.Schema");
            // [EnableReportQueries]: the report queries' collection, as Pragmatic.Persistence.ReportQueries.Engines describes it.
            if (boundary is not null && PragmaticRegistration.EnablesReportQueries(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineReportQueriesDocument) is not null)
                collections.Add("global::Pragmatic.Persistence.ReportQueries.Engines.Documents.ReportQueryDocument.Schema");
            // [EnableJobPersistence]: the job store's queue and schedules, as Pragmatic.Jobs.Engines describes them.
            if (boundary is not null && PragmaticRegistration.EnablesJobPersistence(boundary) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineJobStore) is not null)
            {
                collections.Add("global::Pragmatic.Jobs.Engines.Documents.JobDocument.Schema");
                collections.Add("global::Pragmatic.Jobs.Engines.Documents.RecurringJobDocument.Schema");
            }
            // [Audited]: the trail's three collections and the member changes kept beside it (#1137), beside the boundary's audited entities, as Pragmatic.Audit.Engines describes them.
            if (group.Any(PragmaticRegistration.IsAudited) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineAuditTrail) is not null)
            {
                collections.Add("global::Pragmatic.Audit.Engines.Documents.AuditEntryDocument.Schema");
                collections.Add("global::Pragmatic.Audit.Engines.Documents.AuditSegmentDocument.Schema");
                collections.Add("global::Pragmatic.Audit.Engines.Documents.AuditPrunedRangeDocument.Schema");
                collections.Add("global::Pragmatic.Audit.Engines.Documents.AuditFieldChangeDocument.Schema");
            }
            // [DataSubject]: the subject registry's collections, beside the boundary's data subjects, as Pragmatic.Privacy.Engines describes them.
            if (group.Any(PragmaticRegistration.IsDataSubject) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineSubjectRegistry) is not null)
            {
                collections.Add("global::Pragmatic.Privacy.Engines.Documents.SubjectDocument.Schema");
                collections.Add("global::Pragmatic.Privacy.Engines.Documents.SubjectLookupDocument.Schema");
                collections.Add("global::Pragmatic.Privacy.Engines.Documents.ConsentDocument.Schema");
            }
            // And their keys, which open the ProtectedValue fields there, as Pragmatic.Cryptography.Engines describes them.
            if (group.Any(PragmaticRegistration.IsDataSubject) && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineSubjectKeys) is not null)
                collections.Add("global::Pragmatic.Cryptography.Engines.Documents.SubjectKeyDocument.Schema");
            // A package imported into the boundary whose rows live in its database (PackageStores): its collections, as its engines package
            // describes them.
            if (boundary is not null)
                collections.AddRange(PackageStores.ImportedInto(compilation, boundary, default)
                    .SelectMany(store => store.Documents)
                    .Where(document => compilation.GetTypeByMetadataName(document) is not null)
                    .Select(document => $"global::{document}.Schema"));
            schemas.Add(new DocSchemaModel(VirtualFolderHints.ForType(name, "DocSchema", ns), ns.Length == 0 ? null : ns, name,
                boundary?.Name ?? "the entities of no boundary", collections.ToEquatableArray()));
        }

        return schemas;
    }

    private static string CollectionText(INamedTypeSymbol entity, DocModel model, IEnumerable<PragmaticQuery> queries)
    {
        var softDelete = PragmaticShape.Has(entity, "SoftDeleteAttribute") && model.Field("IsDeleted") is not null;
        var tenant = entity.AllInterfaces.Any(i => i.ToDisplayString() == "Pragmatic.MultiTenancy.ITenantEntity") && model.Field("TenantId") is not null;
        // The shape's members by their fields, which the naming convention may have renamed (tenant_id, is_deleted).
        string FieldOf(string property) => model.Field(property)?.Name ?? property;
        var tenantField = FieldOf("TenantId");
        var liveField = FieldOf("IsDeleted");
        var indexes = new List<(string Name, string[] Fields, bool Unique, string? Live, string? Null, string? Keyed)>();
        void Index(string[] fields, bool unique = false, string? live = null)
        {
            var name = $"IX_{model.Collection}_{string.Join("_", fields)}";
            if (fields.Length > 0 && !indexes.Exists(i => i.Name == name))
                indexes.Add((name, fields, unique, live, null, null));
        }

        // The domain key's unique index (#607), read by the rule the Sql engine and EF Core read it with: its parts in order, the tenant leading
        // unless a part is global, live documents only under soft delete. Without it a second write with the same key was accepted.
        var logicKey = Persistence.Transforms.EntityTransform.CollectLogicKeys(entity);
        if (logicKey.Count > 0)
        {
            var fields = logicKey.Select(p => model.Field(p.Name)?.Name ?? p.Name).ToArray();
            Index(tenant && !logicKey.Any(p => p.IsGlobal) ? fields.Prepend(tenantField).ToArray() : fields, true, softDelete ? liveField : null);
        }

        foreach (var unique in entity.GetAttributes().Where(a => a.AttributeClass?.ToDisplayString() == "Pragmatic.Persistence.Entity.UniqueAttribute"))
        {
            var fields = unique.ConstructorArguments.SelectMany(a => a.Kind == TypedConstantKind.Array ? a.Values.Select(v => v.Value as string) : new[] { a.Value as string })
                .Where(n => n is not null).Select(n => model.Field(n!)?.Name ?? n!).ToList();
            var global = unique.NamedArguments.Any(n => n.Key == "Scope" && n.Value.Value is { } scope && n.Value.Type is INamedTypeSymbol kind
                                                        && kind.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(f => Equals(f.ConstantValue, scope))?.Name == "Global");
            Index(tenant && !global ? fields.Prepend(tenantField).ToArray() : fields.ToArray(), true, softDelete ? liveField : null);
        }

        // A provisioned user's key (#1171), as the other engines read it: the tenant leading, the live documents under a soft delete, and only the
        // documents that hold a key, since a unique index takes every missing one for the same null.
        if (SignInKeyField(entity, model) is { } signInKey)
        {
            var fields = tenant ? new[] { tenantField, signInKey } : new[] { signInKey };
            indexes.Add(($"IX_{model.Collection}_{string.Join("_", fields)}", fields, true, softDelete ? liveField : null, null, signInKey));
        }

        // MaxActive = 1: one open stretch per parent, the Sql engine's IX_{Table}_{ParentKey}_Active, so a write past the mutation's check (the
        // repository, the session) is refused by the store too (#900). Unique on the parent's key among the documents whose ValidTo is null.
        var validTo = model.Field("ValidTo")?.Name;
        if (Persistence.Transforms.EntityTransform.OneOpenStretchParentKey(entity) is { } parentKey && model.Field(parentKey) is { } parentField && validTo is not null)
            indexes.Add(($"IX_{model.Collection}_{parentField.Name}_Active", [parentField.Name], true, null, validTo, null));

        if (softDelete)
            Index([liveField]);
        if (PragmaticShape.Has(entity, "HasOwnerAttribute") && model.Field("OwnerId") is not null)
            Index([FieldOf("OwnerId")]);
        if (tenant)
            Index([tenantField]);
        // [VisibleBy]: each dimension's field is compared with the caller's ids on every read, as the other engines index it.
        foreach (var dimension in Persistence.Transforms.EntityTransform.GetVisibleBy(entity))
        {
            if (model.Field(dimension.Property) is not null)
                Index([FieldOf(dimension.Property)]);
        }

        // A hierarchy's root: its derived types' reads match on the discriminator (#539).
        if (model.Inheritance is { IsRoot: true } inheritance)
            Index([inheritance.Discriminator]);
        // The references are the shape's members: read on the model's type, the entity as the shaped compilation has it. The key is the one the
        // relation names: {Navigation}Id, its ForeignKey, or {Navigation}{LogicKey} towards a logic key (#1174).
        var declaredKeys = Sql.Transforms.PragmaticRelations.References(model.Type, "ManyToOne", "OneToOne").ToList();
        foreach (var reference in model.Type.GetMembers().OfType<IPropertySymbol>().Where(p => DocModel.IsPragmatic(p.Type)).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var keyName = declaredKeys.FirstOrDefault(r => r.Navigation == reference.Name).ForeignKey ?? reference.Name + "Id";
            if (model.Field(keyName) is { } key)
                Index([key.Name]); // a reference's key, named after it (PragmaticRelations): the relation a document keeps
        }

        // [HasCustomFields] (#1149): a grid filters and sorts on a key known at run time, so one wildcard index covers every key under the values
        // field. MongoDB only: Cosmos DB's automatic policy indexes every path already, and its schema creates no index that is not unique.
        if (DocGrids.CustomFieldsField(model) is { } customFields)
            indexes.Add(($"IX_{model.Collection}_{customFields}_Wildcard", [customFields + ".$**"], false, null, null, null));

        // [Index] (#524): not unique, the fields as written; last, as the Sql engine's schema adds them.
        foreach (var declared in Persistence.Transforms.EntityTransform.CollectIndexes(entity))
            Index([.. declared.Columns.Select(n => model.Field(n)?.Name ?? n)]);

        // Cosmos DB: an ORDER BY on several keys needs its composite index. A declared query's default ordering is its sorts with a default
        // direction, by priority; another combination chosen at run time needs its own, which the declaration does not say.
        var composites = new List<string>();
        foreach (var query in queries)
        {
            var keys = query.Sorts.Where(s => s.Direction >= 0).OrderBy(s => s.Priority).Select(s => (Field: model.Field(s.Column), Descending: s.Direction == 1)).ToList();
            if (keys.Count < 2 || keys.Any(k => k.Field is null))
                continue;
            var composite = "new (string, bool)[] { " + string.Join(", ", keys.Select(k => $"(\"/{DocModel.JsonName(k.Field!)}\", {(k.Descending ? "true" : "false")})")) + " }";
            if (!composites.Contains(composite))
                composites.Add(composite);
        }

        var partition = "/" + (model.PartitionKey is { } p ? DocModel.JsonName(p) : "id");
        var indexText = indexes.Select(i => $"new global::Pragmatic.Persistence.Documents.Schema.DocIndex({DocTypeEmitter.Literal(i.Name)}, [{string.Join(", ", i.Fields.Select(DocTypeEmitter.Literal))}]{(i.Unique ? ", Unique: true" : "")}{(i.Live is null ? "" : ", LiveField: " + DocTypeEmitter.Literal(i.Live))}{(i.Null is null ? "" : ", NullField: " + DocTypeEmitter.Literal(i.Null))}{(i.Keyed is null ? "" : ", StringField: " + DocTypeEmitter.Literal(i.Keyed))})");
        // A temporal relation's range, the Sql engine's CK_{Table}_ValidRange (#900): ValidTo null, or not before ValidFrom.
        var ranges = PragmaticShape.Has(entity, "TemporalRelationAttribute") && model.Field("ValidFrom")?.Name is { } validFrom && validTo is not null
            ? $", [new global::Pragmatic.Persistence.Documents.Schema.DocRange({DocTypeEmitter.Literal($"CK_{model.Collection}_ValidRange")}, {DocTypeEmitter.Literal(validFrom)}, {DocTypeEmitter.Literal(validTo)})]"
            : "";
        return $"new global::Pragmatic.Persistence.Documents.Schema.DocCollectionSchema({DocTypeEmitter.Literal(model.Collection!)}, {DocTypeEmitter.Literal(partition)}, [{string.Join(", ", indexText)}], [{string.Join(", ", composites)}]{ranges})";
    }

    /// <summary>
    ///     The stored path of a provisioned user's key (#1171), its own field or its owned identity record's (<c>Identity.ExternalIdentityKey</c>);
    ///     null for any other entity.
    /// </summary>
    private static string? SignInKeyField(INamedTypeSymbol entity, DocModel model)
    {
        if (Identity.Transforms.UserEntityTransform.SignInKeyOf(entity) is not { } path)
            return null;

        var property = path.Substring(path.LastIndexOf('.') + 1);
        var dot = path.IndexOf('.');
        if (dot < 0)
            return model.Field(property)?.Name;

        if (model.Field(path.Substring(0, dot).TrimEnd('!')) is not { Owned: true, Embedded: { } ownedType } owner
            || DocModel.Read(ownedType, [], model.SnakeCase)?.Field(property) is not { } member)
            return null;
        return owner.Name + "." + member.Name;
    }

    /// <summary>Pragmatic's <c>DeriveRootNamespace</c>, as the Sql engine's <c>DefaultSchema</c> uses it.</summary>
    private static string RootNamespace(string ns)
    {
        if (ns.EndsWith(".Entities", StringComparison.Ordinal))
            ns = ns.Substring(0, ns.Length - ".Entities".Length);
        var parts = ns.Split('.');
        return parts.Length >= 2 ? string.Join(".", parts.Take(parts.Length - 1)) : ns;
    }
}
