using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     An <c>[Associates&lt;TParent, TChild&gt;]</c> entity's link (#1140): its two sides' columns, <c>IAssociation</c>, the specifications every
///     engine's save reads the links through, and the rule the save judges a link and a deletion by.
/// </summary>
/// <remarks>
///     The specifications are part of the entity's shape (<see cref="EntityShapeArtifacts.Members" />), so the Sql engine binds them as it binds the
///     temporal ones; the judge itself is the runtime's, one for every engine.
/// </remarks>
internal sealed class AssociationTemplate(EntityMetadataModel model) : CSharpTemplate
{
    private const string Associations = "global::Pragmatic.Persistence.Associations";
    private const string Guid = "global::System.Guid";
    private const string Token = "global::System.Threading.CancellationToken";

    /// <summary>The name of the generated method that registers the rule.</summary>
    public const string RegisterMethodName = "RegisterAssociationRule";

    /// <summary>The name of the generated specification of a record's links.</summary>
    public const string LinksOfMethodName = "AssociationLinksOf";

    /// <summary>The name of the generated paged read of a record's links.</summary>
    public const string ListMethodName = "ListAssociationsAsync";

    private AssociationModel Association => model.Association!;
    private string Self => $"global::{model.FullTypeName}";
    private string Spec => $"global::Pragmatic.Specification.Specification<{Self}>";
    private string Where => $"global::Pragmatic.Specification.Spec<{Self}>.Where";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? SourceInfo => $"{model.TypeName} from {model.Namespace}";
    protected override string? TriggerInfo => $"[Associates] on {model.TypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.TypeName, "Association", model.Namespace), ToSourceText());

    // Only the declaring module writes it: an entity read from a referenced assembly's metadata has no pairs, and is generated there.
    protected override bool Validate() => model is { IsValid: true, Association.Pairs.Length: > 0, BaseEntityFullTypeName: null };

    public override void RenderFile()
    {
        if (!string.IsNullOrEmpty(model.Namespace) && model.Namespace != "<global namespace>")
        {
            AppendNamespace(model.Namespace);
            AppendLine();
        }

        XmlSummary($"The link {model.TypeName} declares with [Associates]: each side's type name and key, checked by every engine's save.");
        Class(model.TypeName, RenderBody,
            accessModifier: TemplateHelpers.ParseAccessibility(model.Accessibility),
            modifiers: new ClassModifiers { Partial = true },
            interfaces: [$"{Associations}.IAssociation"]);
    }

    private void RenderBody()
    {
        RenderColumns();
        AppendLine();
        var role = Association.RoleMember is { } member ? member : "null";
        AppendLine($"object? {Associations}.IAssociation.AssociationRole => {role};");
        AppendLine();
        RenderLinksOf();
        if (Association.IsTemporal)
        {
            AppendLine();
            RenderOverlap();
        }

        AppendLine();
        RenderRegistration();
    }

    private void RenderColumns()
    {
        Column("ParentType", "string", " = \"\";", "The parent's type name.");
        Column("ParentId", Guid, "", "The parent's key.");
        Column("ChildType", "string", " = \"\";", "The child's type name.");
        Column("ChildId", Guid, "", "The child's key.");
    }

    private void Column(string name, string type, string initializer, string summary)
    {
        if (model.AllSourceMemberNames.Contains(name))
            return;
        XmlSummary(summary);
        AppendLine($"public {type} {name} {{ get; set; }}{initializer}");
    }

    private void RenderLinksOf()
    {
        XmlSummary("The links whose given side is the record of the given type name and key.");
        AppendLine($"public static {Spec} {LinksOfMethodName}({Associations}.AssociationSide side, string type, {Guid} key)");
        AppendLine($"    => side == {Associations}.AssociationSide.Parent");
        AppendLine($"        ? {Where}(e => e.ParentType == type && e.ParentId == key)");
        AppendLine($"        : {Where}(e => e.ChildType == type && e.ChildId == key);");
        AppendLine();
        XmlSummary("One page of the links of a record, each with the record on the other side as the caller sees it now (AssociationListing).");
        AppendLine($"public static global::System.Threading.Tasks.Task<global::Pragmatic.Persistence.Query.Results.PagedResult<{Associations}.AssociatedRecord>> {ListMethodName}(");
        AppendLine($"    global::System.IServiceProvider services, {Associations}.AssociationSide side, string type, {Guid} key, int page, int pageSize, {Token} ct = default)");
        AppendLine($"    => {Associations}.AssociationListing.ListAsync(services, {LinksOfMethodName}(side, type, key), side, page, pageSize, ct);");
    }

    private void RenderOverlap()
    {
        var roleParameter = Association.RoleTypeName is { } roleType ? $", {roleType} role" : "";
        var roleCondition = Association.RoleMember is { } member ? $" && e.{member} == role" : "";
        var same = $"e.ParentType == parentType && e.ParentId == parentId && e.ChildType == childType && e.ChildId == childId{roleCondition} && e.PersistenceId != self";
        var parameters = $"string parentType, {Guid} parentId, string childType, {Guid} childId{roleParameter}, {Guid} self, global::System.DateTimeOffset from";

        // The same records and role, another link, a period that meets this one's: an open-ended one meets every link not ended by its start.
        AppendLine($"private static {Spec} __AssociationOverlapping({parameters}, global::System.DateTimeOffset to)");
        AppendLine($"    => {Where}(e => {same} && e.ValidFrom < to && (e.ValidTo == null || e.ValidTo > from));");
        AppendLine();
        AppendLine($"private static {Spec} __AssociationOverlappingOpen({parameters})");
        AppendLine($"    => {Where}(e => {same} && (e.ValidTo == null || e.ValidTo > from));");
        AppendLine();
        var role = Association.RoleMember is { } roleMember ? $", link.{roleMember}" : "";
        var arguments = $"link.ParentType, link.ParentId, link.ChildType, link.ChildId{role}, link.PersistenceId, link.ValidFrom";
        AppendLine($"private static global::System.Threading.Tasks.ValueTask<bool> __AssociationOverlapsAsync({Associations}.IAssociationStore store, {Self} link, {Token} ct)");
        AppendLine($"    => store.ExistsAsync(link.ValidTo is {{ }} to ? __AssociationOverlapping({arguments}, to) : __AssociationOverlappingOpen({arguments}), ct);");
    }

    private void RenderRegistration()
    {
        XmlSummary("Hands the association's pairs to every engine's save.");
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        AppendLine($"internal static void {RegisterMethodName}()");
        AppendLine($"    => {Associations}.AssociationRules.Register(new {Associations}.AssociationRule(");
        AppendLine($"        typeof({Self}),");
        AppendLine("        [");
        foreach (var pair in Association.Pairs)
        {
            AppendLine($"            new {Associations}.AssociationPair(\"{pair.ParentName}\", typeof({pair.ParentFullTypeName}), \"{pair.ChildName}\", typeof({pair.ChildFullTypeName}),");
            AppendLine($"                ({Associations}.AssociationDelete){pair.OnParentDeleted}, ({Associations}.AssociationDelete){pair.OnChildDeleted})");
            AppendLine("            {");
            AppendLine($"                ReadParent = {Associations}.AssociationListing.ReadRecordAsync<{pair.ParentFullTypeName}>,");
            AppendLine($"                ReadChild = {Associations}.AssociationListing.ReadRecordAsync<{pair.ChildFullTypeName}>,");
            AppendLine("            },");
        }

        AppendLine("        ],");
        AppendLine($"        static async (store, side, type, key, ct) => [.. await store.FindAsync({LinksOfMethodName}(side, type, key), ct).ConfigureAwait(false)],");
        AppendLine(Association.IsTemporal
            ? $"        static (store, link, ct) => __AssociationOverlapsAsync(store, ({Self})link, ct)));"
            : "        null));");
    }
}
