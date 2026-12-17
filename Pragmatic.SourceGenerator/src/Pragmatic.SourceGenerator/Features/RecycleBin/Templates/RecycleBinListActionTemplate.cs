using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Templates;

/// <summary>
///     Generates <c>List{Boundary}RecycleBinAction</c>: the deleted rows of every soft-deletable entity of the boundary that the caller may
///     read, without the rows a still-deleted parent will bring back, newest first, one page.
/// </summary>
/// <remarks>
///     <para>
///         Each read lifts the soft delete and nothing else, by the filter's type and by its name, as the restore's own parent check does.
///         Tenant, ownership and access scopes stay: the bin shows what the caller could see before it was deleted, not more.
///     </para>
///     <para>
///         The reads go through each entity's repository with a <c>Spec&lt;T&gt;.Where</c>, which is what every engine compiles: the same
///         file serves EF Core and the Sql and documents engines, which get it among the sources they bind.
///     </para>
/// </remarks>
internal sealed class RecycleBinListActionTemplate(RecycleBinModel model) : CSharpTemplate
{
    private const string ToggleType = "global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle";
    private const string EntryType = "global::Pragmatic.Persistence.RecycleBin.RecycleBinEntry";
    private const string PageType = "global::Pragmatic.Persistence.RecycleBin.RecycleBinPage";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/RecycleBin";
    protected override string? TriggerInfo => $"[RecycleBin] on {model.BoundaryFullTypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.ListActionTypeName, "Action", model.Namespace), ToSourceText());

    protected override bool Validate() => model.IsOnBoundary;

    public override void RenderFile()
    {
        AddUsing("System.Linq");
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary($"SG-generated recycle bin of <see cref=\"global::{model.BoundaryFullTypeName}\"/>: what was deleted, by whom and when.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{model.BoundaryFullTypeName}>]");
        Class(model.ListActionTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"global::Pragmatic.Actions.Abstractions.DomainAction<{PageType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine($"private {ToggleType}? _filterToggle;");
        AppendLine();
        XmlSummary("Only this entity, by its name (<c>Property</c>); every entity of the bin when absent.");
        AppendLine("public string? Type { get; init; }");
        XmlSummary("Deleted at or after this instant.");
        AppendLine("public global::System.DateTimeOffset? From { get; init; }");
        XmlSummary("Deleted before this instant.");
        AppendLine("public global::System.DateTimeOffset? To { get; init; }");
        XmlSummary("The page, 1-based.");
        AppendLine("public int Page { get; init; } = 1;");
        XmlSummary("The rows of a page.");
        AppendLine("public int PageSize { get; init; } = 20;");
        AppendLine();

        AppendLine($"public override async global::System.Threading.Tasks.Task<global::Pragmatic.Result.Result<{PageType}, global::Pragmatic.Result.IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(RenderExecute);
        AppendLine();
        RenderMayRead();
    }

    private void RenderExecute()
    {
        var names = string.Join(", ", model.Types.Select(t => t.TypeName));
        var known = string.Join(" || ", model.Types.Select(t => $"Type == \"{t.TypeName}\""));
        AppendLine(model.Types.Count == 0 ? "if (Type is not null)" : $"if (Type is not null && !({known}))");
        IncreaseIndent();
        AppendLine($"return global::Pragmatic.Result.Result<{PageType}, global::Pragmatic.Result.IError>.Failure(new global::Pragmatic.Result.Http.BadRequestError {{ Reason = \"'\" + Type + \"' is not in this recycle bin, which holds: {names}.\" }});");
        DecreaseIndent();
        AppendLine();
        AppendLine($"var entries = new global::System.Collections.Generic.List<{EntryType}>();");
        AppendLine("var checker = (global::Pragmatic.Authorization.IPermissionChecker?)_services.GetService(typeof(global::Pragmatic.Authorization.IPermissionChecker));");

        for (var i = 0; i < model.Types.Count; i++)
            RenderType(model.Types[i], i);

        AppendLine();
        AppendLine("return global::Pragmatic.Persistence.RecycleBin.RecycleBinPaging.Page(entries, From, To, Page, PageSize);");
    }

    private void RenderType(RecycleBinTypeModel type, int i)
    {
        AppendLine();
        AppendLine($"if ((Type is null || Type == \"{type.TypeName}\") && await MayReadAsync(checker, \"{type.ReadPermission}\", ct).ConfigureAwait(false))");
        Block(() =>
        {
            AppendLine($"using var __liftFilter{i} = _filterToggle?.Disable(typeof({type.FullTypeName}.SoftDeleteFilter));");
            AppendLine($"using var __liftName{i} = _filterToggle?.DisableQueryFilter(\"SoftDelete\");");

            for (var j = 0; j < type.Parents.Count; j++)
            {
                var parent = type.Parents[j];
                // Read with the parent's own filter lifted too: a deleted parent is exactly the row the soft delete hides.
                AppendLine($"using var __liftParent{i}_{j} = _filterToggle?.Disable(typeof({parent.ParentFullTypeName}.SoftDeleteFilter));");
                AppendLine($"var __deletedParents{i}_{j} = (await {Repository(parent.ParentFullTypeName)}.FindAsync(global::Pragmatic.Specification.Spec<{parent.ParentFullTypeName}>.Where(__parent => __parent.IsDeleted), ct).ConfigureAwait(false))");
                AppendLine($"    .Select(__parent => __parent.{parent.ParentKeyMember}).ToHashSet();");
            }

            AppendLine($"var __rows{i} = await {Repository(type.FullTypeName)}.FindAsync(global::Pragmatic.Specification.Spec<{type.FullTypeName}>.Where(__row => __row.IsDeleted), ct).ConfigureAwait(false);");
            AppendLine($"foreach (var __row in __rows{i})");
            Block(() =>
            {
                // A row whose parent is still deleted is left out: restoring the parent brings it back, and nothing else can.
                for (var j = 0; j < type.Parents.Count; j++)
                {
                    var key = type.Parents[j].ForeignKeyPropertyName;
                    AppendLine(type.Parents[j].IsNullable
                        ? $"if (__row.{key} is {{ }} __key{j} && __deletedParents{i}_{j}.Contains(__key{j})) continue;"
                        : $"if (__deletedParents{i}_{j}.Contains(__row.{key})) continue;");
                }

                AppendLine($"entries.Add(new {EntryType}");
                AppendLine("{");
                IncreaseIndent();
                AppendLine($"Type = \"{type.TypeName}\",");
                AppendLine("Id = __row.PersistenceId,");
                // The key until [HasDisplayName] gives an entity a name of its own.
                AppendLine("Name = __row.PersistenceId.ToString(),");
                AppendLine("DeletedBy = __row.DeletedBy,");
                AppendLine("DeletedAt = __row.DeletedAt ?? default,");
                AppendLine($"Restorable = {(type.RestoreMutationFullTypeName is null ? "false" : "true")},");
                DecreaseIndent();
                AppendLine("});");
            });
        });
    }

    private static string Repository(string entityFullTypeName)
        => $"global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<{entityFullTypeName}>>(_services)";

    /// <summary>
    ///     Emits the read check. Without a permission checker the application has no permissions to hold, and every type is shown: the
    ///     route is then as open as every other route of the application.
    /// </summary>
    private void RenderMayRead()
    {
        AppendLine("private static async global::System.Threading.Tasks.ValueTask<bool> MayReadAsync(global::Pragmatic.Authorization.IPermissionChecker? checker, string permission, global::System.Threading.CancellationToken ct)");
        IncreaseIndent();
        AppendLine("=> checker is null || await checker.HasPermissionAsync(permission, ct).ConfigureAwait(false);");
        DecreaseIndent();
    }
}
