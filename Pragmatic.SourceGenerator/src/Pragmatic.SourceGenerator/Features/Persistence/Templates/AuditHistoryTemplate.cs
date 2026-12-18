using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     An <c>[Audited]</c> entity's history, member by member (#1137): the members it records with how and who may read them, their values in the
///     same order, and the paged read of a record's history.
/// </summary>
/// <remarks>
///     <para>
///         Every writer reads the list through <c>IAuditedEntity</c>: EF Core's interceptor compares it with EF Core's original values, the engines'
///         audit phases with the snapshot their entry took when the record was read. So the list is emitted here, from the declaration, and nothing
///         looks the members up at runtime.
///     </para>
///     <para>
///         The foreign keys the relations generate are listed after the declared members: a changed reference is recorded as the new key. A derived
///         entity gets nothing of its own, and records the members its base lists.
///     </para>
/// </remarks>
internal sealed class AuditHistoryTemplate(EntityMetadataModel model) : CSharpTemplate
{
    private const string Auditing = "global::Pragmatic.Persistence.Auditing";
    private const string AuditedEntity = "global::Pragmatic.Persistence.Entity.IAuditedEntity";
    private const string MembersType = $"global::System.Collections.Generic.IReadOnlyList<{Auditing}.AuditMember>";

    /// <summary>The name of the generated paged read of a record's history.</summary>
    public const string ReadMethodName = "ReadHistoryAsync";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? SourceInfo => $"{model.TypeName} from {model.Namespace}";
    protected override string? TriggerInfo => $"[Audited] on {model.TypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.TypeName, "AuditHistory", model.Namespace), ToSourceText());

    protected override bool Validate() => model is { IsValid: true, IsAudited: true, IsFromReference: false, BaseEntityFullTypeName: null };

    public override void RenderFile()
    {
        if (!string.IsNullOrEmpty(model.Namespace) && model.Namespace != "<global namespace>")
        {
            AppendNamespace(model.Namespace);
            AppendLine();
        }

        XmlSummary($"What the history of {model.TypeName} records, member by member, and its paged read.");
        Class(model.TypeName, RenderBody,
            accessModifier: TemplateHelpers.ParseAccessibility(model.Accessibility),
            modifiers: new ClassModifiers { Partial = true },
            interfaces: [AuditedEntity]);
    }

    private void RenderBody()
    {
        var members = Members();

        AppendLine($"private static readonly {MembersType} __auditMembers =");
        AppendLine("[");
        IncreaseIndent();
        foreach (var member in members)
        {
            var permission = member.ReadPermission is null ? "null" : Literal(member.ReadPermission);
            AppendLine($"new(\"{member.Name}\", global::Pragmatic.Persistence.Entity.AuditValue.{ValueName(member.Value)}, {permission}, {(member.PersonalData ? "true" : "false")}),");
        }

        DecreaseIndent();
        AppendLine("];");
        AppendLine();
        AppendLine($"{MembersType} {AuditedEntity}.AuditMembers => __auditMembers;");
        AppendLine();
        AppendLine($"object?[] {AuditedEntity}.AuditValues() => [{string.Join(", ", members.Select(static m => m.Name))}];");
        AppendLine();

        XmlSummary($"One page of a {model.TypeName}'s history, newest first, with the values of the members the caller may not read taken out.");
        AppendLine($"public static global::System.Threading.Tasks.Task<global::Pragmatic.Persistence.Query.Results.PagedResult<{Auditing}.AuditHistoryEntry>> {ReadMethodName}(");
        IncreaseIndent();
        AppendLine("global::System.IServiceProvider services, global::System.Guid id,");
        AppendLine($"{Auditing}.AuditHistoryQuery? query = null, global::System.Threading.CancellationToken ct = default)");
        AppendLine($"=> {Auditing}.AuditHistory.ReadAsync(services, \"{model.TypeName}\", id.ToString(), __auditMembers, query, ct);");
        DecreaseIndent();
    }

    /// <summary>The declared members, then the foreign keys the relations generate and the declaration does not already list.</summary>
    private List<AuditMemberModel> Members()
    {
        var members = model.AuditMembers.ToList();
        var listed = new HashSet<string>(members.Select(static m => m.Name), StringComparer.Ordinal);
        foreach (var generated in model.GeneratedRelationProperties)
        {
            if (generated.Kind == RelationPropertyKind.ForeignKey && listed.Add(generated.Name))
                members.Add(new AuditMemberModel(generated.Name, 0, null, false));
        }

        return members;
    }

    private static string ValueName(int value) => value == 1 ? "ChangedOnly" : "Full";

    private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
