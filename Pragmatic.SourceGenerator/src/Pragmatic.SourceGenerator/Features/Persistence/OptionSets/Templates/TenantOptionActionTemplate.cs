using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>
///     The actions that manage the option table, on its repository and the boundary's unit of work, one body for every engine: the create
///     adds an option to a set (a key the tenant already holds there is a conflict), the update changes an option's label, state or order. The
///     key is never changed: the rows that hold it would stop naming it. The invoker and the dependencies come from ActionsFeature, from the
///     models <see cref="TenantOptionModels" /> builds.
/// </summary>
internal sealed class TenantOptionActionTemplate(TenantOptionTableModel table, bool create) : CSharpTemplate
{
    private const string ValidationError = "global::Pragmatic.Validation.Types.ValidationError";
    private const string Spec = "global::Pragmatic.Specification.Spec";

    private string ActionTypeName => create ? table.CreateActionTypeName : table.UpdateActionTypeName;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(ActionTypeName, "Action", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("Pragmatic.Actions.Abstractions");
        AddUsing("Pragmatic.Actions.Attributes");
        AddUsing("Pragmatic.Result");
        AddUsing("Pragmatic.Result.Http");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary(create
            ? $"SG-generated action: adds an option to a set of <see cref=\"{table.TypeName}\"/>, for the caller's tenant."
            : $"SG-generated action: changes the label, the state or the order of an option of <see cref=\"{table.TypeName}\"/>.");
        AppendLine("[DomainAction]");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(ActionTypeName, create ? RenderCreate : RenderUpdate,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: create ? "DomainAction<global::System.Guid>" : "VoidDomainAction");
    }

    private void RenderFields()
    {
        AppendLine($"private global::Pragmatic.Persistence.Repository.IRepository<{table.TypeName}> _options = null!;");
        AppendLine("private global::Pragmatic.Persistence.Repository.IUnitOfWork _unitOfWork = null!;");
        AppendLine();
    }

    private void RenderCreate()
    {
        RenderFields();
        AppendLine("public required string Set { get; init; }");
        AppendLine("public required string Key { get; init; }");
        AppendLine($"public required {TenantOptionDtoShape.LabelType} Label {{ get; init; }}");
        AppendLine("public int Order { get; init; }");
        AppendLine();
        AppendLine("public override async global::System.Threading.Tasks.Task<Result<global::System.Guid, IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"var refused = {ValidationError}.Valid;");
            RenderLength("Set", TenantOptionMemberModel.MaxSetLength);
            RenderLength("Key", TenantOptionColumns.MaxKeyLength);
            AppendLine("if (refused.IsFailure)");
            IncreaseIndent();
            AppendLine("return Result<global::System.Guid, IError>.Failure(refused);");
            DecreaseIndent();
            AppendLine();
            AppendLine("var set = Set;");
            AppendLine("var key = Key;");
            // Read before the write, through the table's filters: the tenant's own set. The unique index answers for two callers at once.
            AppendLine($"if (await _options.ExistsAsync({Spec}<{table.TypeName}>.Where(o => o.Set == set && o.Key == key), ct).ConfigureAwait(false))");
            IncreaseIndent();
            AppendLine("return Result<global::System.Guid, IError>.Failure(ConflictError.DuplicateKey(nameof(Key), key));");
            DecreaseIndent();
            AppendLine();
            AppendLine($"var option = new {table.TypeName} {{ Set = set, Key = key, Label = Label, Order = Order }};");
            AppendLine("_options.Add(option);");
            AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
            AppendLine("return option.Id;");
        });
    }

    private void RenderUpdate()
    {
        RenderFields();
        AppendLine("public required global::System.Guid Id { get; init; }");
        AppendLine($"public {TenantOptionDtoShape.LabelType}? Label {{ get; init; }}");
        AppendLine("public bool? Active { get; init; }");
        AppendLine("public int? Order { get; init; }");
        AppendLine();
        AppendLine("public override async global::System.Threading.Tasks.Task<VoidResult<IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            // Through the table's filters: an option of another tenant is not found, as one that does not exist.
            AppendLine("var option = await _options.GetByIdAsync(Id, ct).ConfigureAwait(false);");
            AppendLine("if (option is null)");
            IncreaseIndent();
            AppendLine($"return VoidResult<IError>.Failure(NotFoundError.For(\"{table.TypeName}\", Id.ToString()));");
            DecreaseIndent();
            AppendLine();
            AppendLine("if (Label is not null) option.Label = Label;");
            AppendLine("if (Active is { } active) option.Active = active;");
            AppendLine("if (Order is { } order) option.Order = order;");
            AppendLine("_options.Update(option);");
            AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
            AppendLine("return Success;");
        });
    }

    private void RenderLength(string member, int max)
    {
        AppendLine($"if ({member} is not {{ Length: > 0 and <= {max} }})");
        IncreaseIndent();
        AppendLine($"refused = refused.WithFor(nameof({member}), \"validation.length\", (\"min\", 1), (\"max\", {max}));");
        DecreaseIndent();
    }
}
