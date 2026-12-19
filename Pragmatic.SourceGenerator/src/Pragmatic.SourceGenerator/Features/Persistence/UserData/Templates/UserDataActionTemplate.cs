using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Templates;

/// <summary>
///     Generates one operation of an <c>[EnableUserData]</c> boundary (<c>ListCatalogUserDataAction</c>, …): its inputs, and a call into
///     <c>UserData&lt;TBoundary&gt;</c>, which decides what the caller may read and change.
/// </summary>
internal sealed class UserDataActionTemplate(UserDataBoundaryModel model, UserDataOperation operation) : CSharpTemplate
{
    private const string Error = "global::Pragmatic.Result.IError";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/UserData";
    protected override string? TriggerInfo => $"[EnableUserData] on {model.BoundaryFullTypeName}";

    private string TypeName => model.ActionTypeName(operation);

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(TypeName, "Action", model.Namespace), ToSourceText());

    protected override bool Validate() => model.IsOnBoundary;

    public override void RenderFile()
    {
        AppendNamespace(model.Namespace);
        AppendLine();

        XmlSummary($"SG-generated {operation} of the users' profile data of <see cref=\"global::{model.BoundaryFullTypeName}\"/>.");
        AppendLine("[global::Pragmatic.Actions.Attributes.DomainAction]");
        AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{model.BoundaryFullTypeName}>]");
        var returnType = UserDataOperationModels.ReturnType(operation);
        Class(TypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: returnType is null
                ? "global::Pragmatic.Actions.Abstractions.VoidDomainAction"
                : $"global::Pragmatic.Actions.Abstractions.DomainAction<{returnType}>");
    }

    private void RenderBody()
    {
        AppendLine("private global::System.IServiceProvider _services = null!;");
        AppendLine();
        foreach (var input in UserDataOperationModels.Inputs(operation))
            AppendLine(input.IsRequired
                ? $"public required {input.TypeName} {input.Name} {{ get; init; }}"
                : $"public {input.TypeName} {input.Name} {{ get; init; }}");
        AppendLine();

        var returnType = UserDataOperationModels.ReturnType(operation);
        var result = returnType is null ? $"global::Pragmatic.Result.VoidResult<{Error}>" : $"global::Pragmatic.Result.Result<{returnType}, {Error}>";
        AppendLine($"public override async global::System.Threading.Tasks.Task<{result}> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(() =>
        {
            AppendLine($"var userData = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<{model.Service}>(_services);");
            AppendLine($"return await userData.{Call()}.ConfigureAwait(false);");
        });
    }

    private string Call() => operation switch
    {
        UserDataOperation.List => "ListAsync(Kind, Target, ct)",
        UserDataOperation.Get => "GetAsync(Id, ct)",
        UserDataOperation.Default => "DefaultAsync(Kind, Target, ct)",
        UserDataOperation.Save => "SaveAsync(Kind, Target, Name, Payload, IsDefault, ct)",
        UserDataOperation.Update => "UpdateAsync(Id, Name, Payload, IsDefault, ct)",
        UserDataOperation.Share => "ShareAsync(Id, Role, Tenant, ct)",
        _ => "DeleteAsync(Id, ct)",
    };
}
