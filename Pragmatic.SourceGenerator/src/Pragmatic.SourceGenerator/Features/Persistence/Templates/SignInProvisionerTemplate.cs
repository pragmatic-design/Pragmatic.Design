using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

using static Pragmatic.SourceGenerator.Core.TemplateHelpers;

namespace Pragmatic.SourceGenerator.Features.Persistence.Templates;

/// <summary>
///     Generates <c>{User}.SignInProvisioner</c> (#1171): the <c>ISignInProvisioner&lt;TUser&gt;</c> of a <c>[PragmaticUser]</c> entity that
///     implements <c>IProvisionedOnSignIn&lt;TSelf&gt;</c>.
/// </summary>
/// <remarks>
///     <para>
///         Finds the user the signed-in subject is, through the repository's specification read every engine serves, and when there is none
///         creates it with the entity's own <c>Provision</c> and saves it through the boundary's unit of work. The answer is kept for the
///         scope: the startup step and the resolver ask in the same request, and the second gets the first's user without a read.
///     </para>
///     <para>
///         Two first requests for one subject both find nothing and both insert. The unique index the generator adds on the key refuses the
///         second; that one forgets its row, so the unit of work does not try it again on the action's save, and reads the first one's.
///     </para>
/// </remarks>
internal sealed class SignInProvisionerTemplate : CSharpTemplate
{
    /// <summary>The nested type name.</summary>
    public const string ClassName = "SignInProvisioner";

    private const string Violation = "global::Pragmatic.Persistence.Repository.PersistenceRuleViolationException";

    private readonly EntityMetadataModel _model;

    public SignInProvisionerTemplate(EntityMetadataModel model) => _model = model;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? SourceInfo => $"{_model.TypeName} from {_model.Namespace}";
    protected override string? TriggerInfo => $"IProvisionedOnSignIn<{_model.TypeName}> on {_model.TypeName}";

    public override Artifact RenderOutput() => new(
        VirtualFolderHints.ForType(_model.TypeName, ClassName, _model.Namespace),
        ToSourceText());

    protected override bool Validate()
        => _model.IsValid && !_model.IsFromReference && !string.IsNullOrEmpty(_model.SignInKey);

    public override void RenderFile()
    {
        if (!string.IsNullOrEmpty(_model.Namespace) && _model.Namespace != "<global namespace>")
        {
            AppendNamespace(_model.Namespace);
            AppendLine();
        }

        Class(_model.TypeName, RenderProvisioner,
            accessModifier: ParseAccessibility(_model.Accessibility),
            modifiers: new ClassModifiers { Partial = true });
    }

    private void RenderProvisioner()
    {
        var entity = $"global::{_model.FullTypeName}";
        var keyed = RepositoryTemplate.KeyedServiceAttribute(_model);

        XmlSummary($"Finds the <see cref=\"{_model.TypeName}\"/> the signed-in subject is, and creates it on the subject's first request.");
        AppendLine($"public sealed class {ClassName}(");
        IncreaseIndent();
        AppendLine("global::Pragmatic.Identity.ICurrentUser currentUser,");
        AppendLine($"global::Pragmatic.Persistence.Repository.IRepository<{entity}> users,");
        AppendLine($"{keyed}global::Pragmatic.Persistence.Repository.IUnitOfWork unitOfWork)");
        AppendLine($": global::Pragmatic.Identity.ISignInProvisioner<{entity}>");
        DecreaseIndent();
        Block(RenderMembers);
    }

    private void RenderMembers()
    {
        var entity = $"global::{_model.FullTypeName}";
        var specifications = $"global::{(string.IsNullOrEmpty(_model.Namespace) || _model.Namespace == "<global namespace>" ? "" : _model.Namespace + ".")}{_model.TypeName}Specifications";
        // The key read null-safe: Provision may leave an owned identity record out, which the check below reports.
        var key = _model.SignInKey!.Replace("!.", "?.");

        AppendLine($"private global::System.Threading.Tasks.Task<{entity}?>? _user;");
        AppendLine();

        XmlInheritDoc();
        AppendLine($"public global::System.Threading.Tasks.Task<{entity}?> FindOrProvisionAsync(global::System.Threading.CancellationToken ct = default)");
        IncreaseIndent();
        AppendLine("=> _user ??= ResolveAsync(ct);");
        DecreaseIndent();
        AppendLine();

        AppendLine($"private async global::System.Threading.Tasks.Task<{entity}?> ResolveAsync(global::System.Threading.CancellationToken ct)");
        Block(() =>
        {
            AppendLine("if (global::Pragmatic.Identity.ExternalSignIn.Of(currentUser) is not { } signIn)");
            IncreaseIndent();
            AppendLine("return null;");
            DecreaseIndent();
            AppendLine();

            AppendLine($"var found = await users.FirstOrDefaultAsync({specifications}.BySignInKey(signIn.IdentityKey), ct).ConfigureAwait(false);");
            AppendLine("if (found is not null)");
            Block(() =>
            {
                // Through the interface: Refresh has a default body, which the entity's own type does not expose.
                AppendLine($"if (((global::Pragmatic.Identity.IProvisionedOnSignIn<{entity}>)found).Refresh(signIn))");
                IncreaseIndent();
                AppendLine("await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
                DecreaseIndent();
                AppendLine("return found;");
            });
            AppendLine();

            AppendLine($"var created = {entity}.Provision(signIn);");
            AppendLine($"if (created.{key} != signIn.IdentityKey)");
            IncreaseIndent();
            AppendLine("throw new global::System.InvalidOperationException(");
            AppendLine($"    \"{_model.TypeName}.Provision has to set {_model.SignInKey!.Replace("!", "")} to the sign-in's IdentityKey: it is the key the user is found by on every later request.\");");
            DecreaseIndent();
            AppendLine();

            AppendLine("users.Add(created);");
            AppendLine("try");
            Block(() =>
            {
                AppendLine("await unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
                AppendLine("return created;");
            });
            AppendLine($"catch ({Violation} e) when (e.Error is global::Pragmatic.Result.Database.DbConflictError)");
            Block(() =>
            {
                Comment("Another request for the same subject inserted first: the unique index refused this row. Forget it, or the action's save");
                Comment("would try it again, and read the one that was written.");
                AppendLine("unitOfWork.Detach(created);");
                AppendLine($"return await users.FirstOrDefaultAsync({specifications}.BySignInKey(signIn.IdentityKey), ct).ConfigureAwait(false);");
            });
        });
    }
}
