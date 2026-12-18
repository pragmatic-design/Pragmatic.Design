using System.Linq;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;

/// <summary>
///     The actions that manage the definitions table, on its repository and the boundary's unit of work, one body for every engine: the create
///     defines a field of one of the boundary's <c>[HasCustomFields]</c> entities (an id the tenant already uses there is a conflict), the
///     update changes a definition. The id and the kind are never changed: the values rows hold are keyed by the one and shaped by the other.
/// </summary>
/// <remarks>
///     A choice draws its options from its own list or from an option set, never both; any other kind from neither. An empty permission is no
///     permission: the field is read or written by whoever reads or writes the row.
/// </remarks>
internal sealed class CustomFieldDefinitionActionTemplate(CustomFieldBoundaryModel boundary, bool create) : CSharpTemplate
{
    private const string ValidationError = "global::Pragmatic.Validation.Types.ValidationError";
    private const string Spec = "global::Pragmatic.Specification.Spec";
    private const string Choice = CustomFieldDtoShape.KindType + ".Choice";

    private CustomFieldTableModel Table => boundary.Table;
    private string ActionTypeName => create ? Table.CreateActionTypeName : Table.UpdateActionTypeName;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/CustomFields";
    protected override string? TriggerInfo => Table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(ActionTypeName, "Action", Table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("Pragmatic.Actions.Abstractions");
        AddUsing("Pragmatic.Actions.Attributes");
        AddUsing("Pragmatic.Result");
        AddUsing("Pragmatic.Result.Http");
        AppendNamespace(Table.Namespace);
        AppendLine();

        XmlSummary(create
            ? $"SG-generated action: defines a custom field in <see cref=\"{Table.TypeName}\"/>, for the caller's tenant."
            : $"SG-generated action: changes a definition of <see cref=\"{Table.TypeName}\"/>, its id and kind aside.");
        AppendLine("[DomainAction]");
        if (Table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{Table.BoundaryFullTypeName}>]");
        Class(ActionTypeName, create ? RenderCreate : RenderUpdate,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: create ? "DomainAction<global::System.Guid>" : "VoidDomainAction");
    }

    private void RenderFields()
    {
        AppendLine($"private global::Pragmatic.Persistence.Repository.IRepository<{Table.TypeName}> _definitions = null!;");
        AppendLine("private global::Pragmatic.Persistence.Repository.IUnitOfWork _unitOfWork = null!;");
        AppendLine();
    }

    private void RenderCreate()
    {
        RenderFields();
        AppendLine("public required string EntityType { get; init; }");
        AppendLine("public required string FieldId { get; init; }");
        AppendLine($"public required {CustomFieldDtoShape.KindType} Kind {{ get; init; }}");
        AppendLine($"public required {CustomFieldDtoShape.LabelType} Label {{ get; init; }}");
        AppendLine("public bool Required { get; init; }");
        AppendLine($"public {CustomFieldDtoShape.OptionsType}? Options {{ get; init; }}");
        AppendLine("public string? OptionSet { get; init; }");
        AppendLine("public int Order { get; init; }");
        AppendLine("public string? ReadPermission { get; init; }");
        AppendLine("public string? WritePermission { get; init; }");
        AppendLine();
        AppendLine("public override async global::System.Threading.Tasks.Task<Result<global::System.Guid, IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"var options = Options ?? new {CustomFieldDtoShape.OptionsType}();");
            AppendLine("var optionSet = string.IsNullOrEmpty(OptionSet) ? null : OptionSet;");
            AppendLine($"var refused = {ValidationError}.Valid;");
            var known = string.Join(" or ", boundary.Entities.Select(e => $"\"{ShortName(e)}\""));
            AppendLine($"if (EntityType is not ({known}))");
            Refuse("EntityType", "validation.oneof", $"(\"values\", \"{string.Join(", ", boundary.Entities.Select(ShortName))}\")");
            AppendLine("if (!global::Pragmatic.Persistence.CustomFields.CustomFieldIds.IsValid(FieldId))");
            Refuse("FieldId", "validation.regex", "(\"pattern\", \"^[A-Za-z][A-Za-z0-9_-]{0,63}$\")");
            AppendLine("if (Label is null || Label.IsEmpty)");
            Refuse("Label", "validation.required");
            AppendLine("refused = Check(refused, Kind, options, optionSet, ReadPermission, WritePermission);");
            AppendLine("if (refused.IsFailure)");
            IncreaseIndent();
            AppendLine("return Result<global::System.Guid, IError>.Failure(refused);");
            DecreaseIndent();
            AppendLine();
            AppendLine("var entityType = EntityType;");
            AppendLine("var fieldId = FieldId;");
            // Read before the write, through the table's filters: the tenant's own fields. The unique index answers for two callers at once.
            AppendLine($"if (await _definitions.ExistsAsync({Spec}<{Table.TypeName}>.Where(d => d.EntityType == entityType && d.FieldId == fieldId), ct).ConfigureAwait(false))");
            IncreaseIndent();
            AppendLine("return Result<global::System.Guid, IError>.Failure(ConflictError.DuplicateKey(nameof(FieldId), fieldId));");
            DecreaseIndent();
            AppendLine();
            AppendLine($"var definition = new {Table.TypeName}");
            AppendLine("{");
            IncreaseIndent();
            AppendLine("EntityType = entityType, FieldId = fieldId, Kind = Kind, Label = Label!, Required = Required, Options = options, OptionSet = optionSet,");
            AppendLine("Order = Order, ReadPermission = NullIfEmpty(ReadPermission), WritePermission = NullIfEmpty(WritePermission),");
            DecreaseIndent();
            AppendLine("};");
            AppendLine("_definitions.Add(definition);");
            AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
            AppendLine("return definition.Id;");
        });
        RenderRules();
    }

    private void RenderUpdate()
    {
        RenderFields();
        AppendLine("public required global::System.Guid Id { get; init; }");
        AppendLine($"public {CustomFieldDtoShape.LabelType}? Label {{ get; init; }}");
        AppendLine("public bool? Required { get; init; }");
        AppendLine($"public {CustomFieldDtoShape.OptionsType}? Options {{ get; init; }}");
        XmlSummary("The option set a choice draws from; an empty text takes it away.");
        AppendLine("public string? OptionSet { get; init; }");
        AppendLine("public int? Order { get; init; }");
        XmlSummary("Who may read the field; an empty text takes the permission away.");
        AppendLine("public string? ReadPermission { get; init; }");
        XmlSummary("Who may write the field; an empty text takes the permission away.");
        AppendLine("public string? WritePermission { get; init; }");
        AppendLine();
        AppendLine("public override async global::System.Threading.Tasks.Task<VoidResult<IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            // Through the table's filters: a definition of another tenant is not found, as one that does not exist.
            AppendLine("var definition = await _definitions.GetByIdAsync(Id, ct).ConfigureAwait(false);");
            AppendLine("if (definition is null)");
            IncreaseIndent();
            AppendLine($"return VoidResult<IError>.Failure(NotFoundError.For(\"{Table.TypeName}\", Id.ToString()));");
            DecreaseIndent();
            AppendLine();
            AppendLine("var options = Options ?? definition.Options;");
            AppendLine("var optionSet = OptionSet is null ? definition.OptionSet : NullIfEmpty(OptionSet);");
            AppendLine("var read = ReadPermission is null ? definition.ReadPermission : NullIfEmpty(ReadPermission);");
            AppendLine("var write = WritePermission is null ? definition.WritePermission : NullIfEmpty(WritePermission);");
            AppendLine($"var refused = {ValidationError}.Valid;");
            AppendLine("if (Label is { IsEmpty: true })");
            Refuse("Label", "validation.required");
            AppendLine("refused = Check(refused, definition.Kind, options, optionSet, read, write);");
            AppendLine("if (refused.IsFailure)");
            IncreaseIndent();
            AppendLine("return VoidResult<IError>.Failure(refused);");
            DecreaseIndent();
            AppendLine();
            AppendLine("if (Label is not null) definition.Label = Label;");
            AppendLine("if (Required is { } required) definition.Required = required;");
            AppendLine("if (Order is { } order) definition.Order = order;");
            AppendLine("definition.Options = options;");
            AppendLine("definition.OptionSet = optionSet;");
            AppendLine("definition.ReadPermission = read;");
            AppendLine("definition.WritePermission = write;");
            AppendLine("_definitions.Update(definition);");
            AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
            AppendLine("return Success;");
        });
        RenderRules();
    }

    /// <summary>The rules the create and the update share: where a choice's options come from, and how long the texts are.</summary>
    private void RenderRules()
    {
        AppendLine();
        AppendLine($"private static {ValidationError} Check({ValidationError} refused, {CustomFieldDtoShape.KindType} kind, {CustomFieldDtoShape.OptionsType} options, string? optionSet, string? read, string? write)");
        Block(() =>
        {
            AppendLine($"if (kind == {Choice} && options.Count == 0 && optionSet is null)");
            Refuse("Options", "validation.required");
            AppendLine($"if (options.Count > 0 && (kind != {Choice} || optionSet is not null))");
            Refuse("Options", "validation.maxcount", "(\"max\", 0)");
            AppendLine($"if (optionSet is not null && kind != {Choice})");
            Refuse("OptionSet", "validation.maxlength", "(\"max\", 0)");
            Length("optionSet", "OptionSet", CustomFieldColumns.MaxOptionSetLength);
            Length("read", "ReadPermission", CustomFieldColumns.MaxPermissionLength);
            Length("write", "WritePermission", CustomFieldColumns.MaxPermissionLength);
            AppendLine("return refused;");
        });
        AppendLine();
        AppendLine("private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;");
    }

    private void Length(string local, string member, int max)
    {
        AppendLine($"if ({local} is {{ Length: > {max} }})");
        Refuse(member, "validation.length", $"(\"min\", 1), (\"max\", {max})");
    }

    private void Refuse(string member, string key, string? parameters = null)
    {
        IncreaseIndent();
        AppendLine($"refused = refused.WithFor(nameof({member}), \"{key}\"{(parameters is null ? "" : ", " + parameters)});");
        DecreaseIndent();
    }

    /// <summary>The entity's name in the boundary, the key its definitions are stored under (<c>Property</c>).</summary>
    private static string ShortName(string fullTypeName) => fullTypeName.Substring(fullTypeName.LastIndexOf('.') + 1);
}
