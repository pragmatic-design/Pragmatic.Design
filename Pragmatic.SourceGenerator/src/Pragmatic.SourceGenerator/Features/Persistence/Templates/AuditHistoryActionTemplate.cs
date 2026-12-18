using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     Generates <c>Read{Entity}HistoryAction</c> (#1137): one page of an <c>[Audited]</c> record's history, routed as
///     <c>GET /api/{boundary}/{entities}/{id}/history</c>, with the values of the members the caller may not read taken out.
/// </summary>
/// <remarks>
///     <para>
///         The record is read first, through the entity's repository: a caller reads the history of a record it can see, in its tenant and its
///         access scopes, and of no other. The soft delete is lifted for that read, by the filter's type and by its name as the recycle bin
///         does: the history of a deleted record is still its history.
///     </para>
///     <para>The history itself comes from the entity's generated <c>ReadHistoryAsync</c>, which knows the members and their permissions.</para>
/// </remarks>
internal sealed class AuditHistoryActionTemplate(EntityMetadataModel model) : CSharpTemplate
{
    private const string PageType = "global::Pragmatic.Persistence.Query.Results.PagedResult<global::Pragmatic.Persistence.Auditing.AuditHistoryEntry>";
    private const string ResultType = $"global::Pragmatic.Result.Result<{PageType}, global::Pragmatic.Result.IError>";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[Audited] on {model.TypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(AuditHistoryActions.ActionTypeName(model), "Action", model.Namespace), ToSourceText());

    protected override bool Validate() => AuditHistoryActions.Applies(model);

    public override void RenderFile()
    {
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary($"SG-generated read of a <see cref=\"global::{model.FullTypeName}\"/>'s history, member by member.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{model.BoundaryTypeFullName}>]");
        Class(AuditHistoryActions.ActionTypeName(model), RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: $"global::Pragmatic.Actions.Abstractions.DomainAction<{PageType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine("private global::Pragmatic.Persistence.Query.Filters.IQueryFilterToggle? _filterToggle;");
        AppendLine();
        XmlSummary("The record whose history is read.");
        AppendLine("public global::System.Guid Id { get; init; }");
        XmlSummary("Only this member's changes; every member's when absent.");
        AppendLine("public string? Member { get; init; }");
        XmlSummary("Changes at or after this instant.");
        AppendLine("public global::System.DateTimeOffset? From { get; init; }");
        XmlSummary("Changes before this instant.");
        AppendLine("public global::System.DateTimeOffset? Until { get; init; }");
        XmlSummary("The page, 1-based.");
        AppendLine("public int Page { get; init; } = 1;");
        XmlSummary("The changes of a page.");
        AppendLine($"public int PageSize {{ get; init; }} = {AuditHistoryActions.DefaultPageSize};");
        AppendLine();

        AppendLine($"public override async global::System.Threading.Tasks.Task<{ResultType}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            if (model.IsSoftDelete)
            {
                AppendLine($"using var __liftFilter = _filterToggle?.Disable(typeof(global::{model.FullTypeName}.SoftDeleteFilter));");
                AppendLine("using var __liftName = _filterToggle?.DisableQueryFilter(\"SoftDelete\");");
            }

            AppendLine($"var record = await global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Persistence.Repository.IReadRepository<global::{model.FullTypeName}>>(_services)");
            AppendLine("    .GetByIdAsync(Id, ct).ConfigureAwait(false);");
            AppendLine("if (record is null)");
            AppendLine($"    return global::Pragmatic.Result.Http.NotFoundError.For(\"{model.TypeName}\", Id);");
            AppendLine();
            AppendLine("var query = new global::Pragmatic.Persistence.Auditing.AuditHistoryQuery { Member = Member, From = From, Until = Until, Page = Page, PageSize = PageSize };");
            AppendLine($"return await global::{model.FullTypeName}.{AuditHistoryTemplate.ReadMethodName}(_services, Id, query, ct).ConfigureAwait(false);");
        });
    }
}
