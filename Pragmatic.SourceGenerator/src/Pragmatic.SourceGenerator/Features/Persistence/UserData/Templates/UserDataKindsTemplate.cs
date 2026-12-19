using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Templates;

/// <summary>
///     Emits <c>_Infra.UserData.Kinds.g.cs</c>: each <c>[UserData("kind")]</c> type of the assembly registered as its kind's payload when the
///     assembly loads, so a document of that kind is read as the type and nothing is looked up by name.
/// </summary>
internal sealed class UserDataKindsTemplate(string generatedNamespace, EquatableArray<UserDataKindModel> kinds) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/UserData";
    protected override string? TriggerInfo => $"{kinds.Length} [UserData] type(s)";

    protected override bool Validate() => kinds.Any(static k => k.Kind.Length > 0);

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForAssembly("UserData", "Kinds"), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(generatedNamespace);
        AppendLine();

        XmlSummary("Registers the kinds of user profile data this assembly declares.");
        Class("PragmaticUserDataKinds", RenderBody,
            accessModifier: AccessModifier.Internal,
            modifiers: new ClassModifiers { IsStatic = true });
    }

    private void RenderBody()
    {
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        AppendLine("internal static void Register()");
        Block(() =>
        {
            foreach (var kind in kinds.Where(static k => k.Kind.Length > 0))
                AppendLine($"global::Pragmatic.Persistence.UserData.UserDataKinds.Register<{kind.FullyQualifiedName}>(\"{StringHelper.CSharpLiteral(kind.Kind)}\");");
        });
    }
}
