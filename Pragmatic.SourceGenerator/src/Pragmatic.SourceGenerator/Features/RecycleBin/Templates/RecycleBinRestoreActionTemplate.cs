using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;

namespace Pragmatic.SourceGenerator.Features.RecycleBin.Templates;

/// <summary>
///     Generates <c>RestoreFrom{Boundary}RecycleBinAction</c>: a switch on the entity's name that calls the restore the boundary already has
///     for it, through that mutation's own invoker.
/// </summary>
/// <remarks>
///     The invoker is the whole point: it checks the restore's permission, refuses a parent still deleted or a unique value taken since,
///     and runs whatever the restore itself does. The bin adds a way to reach it and no rule of its own. Every name in the switch is known
///     at build time, so nothing is looked up by name at runtime.
/// </remarks>
internal sealed class RecycleBinRestoreActionTemplate(RecycleBinModel model) : CSharpTemplate
{
    private const string VoidResult = "global::Pragmatic.Result.VoidResult<global::Pragmatic.Result.IError>";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/RecycleBin";
    protected override string? TriggerInfo => $"[RecycleBin] on {model.BoundaryFullTypeName}";

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.RestoreActionTypeName, "Action", model.Namespace), ToSourceText());

    protected override bool Validate() => model.IsOnBoundary;

    public override void RenderFile()
    {
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary($"SG-generated restore from the recycle bin of <see cref=\"global::{model.BoundaryFullTypeName}\"/>, through the restore of the row's own type.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{model.BoundaryFullTypeName}>]");
        Class(model.RestoreActionTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: "global::Pragmatic.Actions.Abstractions.VoidDomainAction");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine();
        XmlSummary("The entity's name, as the bin lists it (<c>Property</c>).");
        AppendLine("public required string Type { get; init; }");
        XmlSummary("The row's key.");
        AppendLine("public required global::System.Guid Id { get; init; }");
        AppendLine();
        AppendLine($"public override async global::System.Threading.Tasks.Task<{VoidResult}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine("switch (Type)");
            Block(() =>
            {
                foreach (var type in model.Types)
                    RenderCase(type);

                AppendLine("default:");
                IncreaseIndent();
                AppendLine($"return {VoidResult}.Failure(global::Pragmatic.Result.Http.NotFoundError.For(\"RecycleBinType\", Type));");
                DecreaseIndent();
            });
        });
    }

    private void RenderCase(RecycleBinTypeModel type)
    {
        AppendLine($"case \"{type.TypeName}\":");
        Block(() =>
        {
            if (type.RestoreMutationFullTypeName is not { } restore)
            {
                AppendLine($"return {VoidResult}.Failure(new global::Pragmatic.Result.Http.BadRequestError {{ Reason = \"{StringHelper.CSharpLiteral($"'{type.TypeName}' cannot be restored from the recycle bin: {type.NotRestorableReason}.")}\" }});");
                return;
            }

            AppendLine($"var invoker = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<global::Pragmatic.Actions.Invoker.IMutationInvoker<{restore}, {type.FullTypeName}>>(_services);");
            AppendLine($"var result = await invoker.InvokeAsync(new {restore} {{ Id = Id }}, ct).ConfigureAwait(false);");
            AppendLine($"return result.IsSuccess ? Success : {VoidResult}.Failure(result.Error);");
        });
    }
}
