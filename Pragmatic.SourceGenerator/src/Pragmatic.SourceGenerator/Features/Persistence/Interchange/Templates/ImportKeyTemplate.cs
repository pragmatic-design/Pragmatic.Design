using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Interchange.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Interchange.Templates;

/// <summary>
///     Generates <c>{Entity}ImportKey</c> (#1142): the specification an update import finds a row's record with, <c>e.{Key} == value</c>.
/// </summary>
/// <remarks>
///     One text for every engine, written by whichever persists the entity: EF Core translates the expression itself; the Sql and documents
///     engines add it to the sources whose <c>Spec&lt;T&gt;.Where</c> leaves they compile, as they add a grid filter's. A lookup this generator
///     wrote into an import action would be a call site no engine sees.
/// </remarks>
internal sealed class ImportKeyTemplate(ImportKeyModel model) : CSharpTemplate
{
    public string TypeName => InterchangeNames.ImportKey(model.EntityTypeName);

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/Persistence";
    protected override string? TriggerInfo => $"[Importable(Key = \"{model.Member}\")] on {model.EntityTypeName}";

    public string Hint => VirtualFolderHints.ForType(TypeName, "ImportKey", model.Namespace);

    public override Artifact RenderOutput() => new(Hint, ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(model.Namespace);
        AppendLine();
        XmlSummary($"The record of <see cref=\"global::{model.EntityFullTypeName}\"/> an update import matches a row's key with.");
        Class(TypeName, () =>
        {
            XmlSummary($"The records whose {model.Member} is <paramref name=\"value\"/>.");
            AppendLine($"public static global::Pragmatic.Specification.ISpecification<global::{model.EntityFullTypeName}> Matching({model.ValueType} value)");
            AppendLine($"    => global::Pragmatic.Specification.Spec<global::{model.EntityFullTypeName}>.Where(e => e.{model.Member} == value);");
        }, accessModifier: AccessModifier.Public, modifiers: new ClassModifiers { IsStatic = true });
    }
}
