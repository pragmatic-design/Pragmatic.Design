using System.Linq;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary>
///     <c>{Boundary}DisplayNames</c>: each <c>[HasDisplayName]</c> entity's statements in every dialect, registered for the saves at module load;
///     the tokens its patterns may name; and the two set-based operations nothing else runs — installing the triggers, and recomputing every name
///     in key-range batches after a pattern changes. Neither reads a row into the application.
/// </summary>
/// <param name="boundary">The boundary and its entities.</param>
/// <param name="snakeCase">The project's naming convention, which the statements' tables and columns follow.</param>
internal sealed partial class DisplayNameStatementsTemplate(DisplayNameBoundaryModel boundary, bool snakeCase) : CSharpTemplate
{
    private const string Ns = "global::Pragmatic.Persistence.DisplayNames";
    private const string Task = "global::System.Threading.Tasks.Task";
    private const string Token = "global::System.Threading.CancellationToken";

    private DisplayNameTableModel Table => boundary.Table;

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => Table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(Table.StatementsTypeName, "DisplayNames", Table.Namespace), ToSourceText());

    protected override bool Validate() => boundary.Entities.Count > 0;

    public override void RenderFile()
    {
        AppendNamespace(Table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated display names of the {Table.BoundaryName ?? Table.Namespace} boundary: the statements that compose them in the database.");
        Class(Table.StatementsTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { IsStatic = true, Partial = true });
    }

    private void RenderBody()
    {
        RenderRegistration();
        AppendLine();
        RenderTokens();
        AppendLine();
        RenderEnsureTriggers();
        AppendLine();
        RenderRecompute();
        AppendLine();
        RenderDatabase();
    }

    private void RenderRegistration()
    {
        AppendLine($"private static readonly global::System.Type[] Types = [{string.Join(", ", boundary.Entities.Select(e => $"typeof(global::{e.FullTypeName})"))}];");
        AppendLine();
        XmlSummary("Hands every engine's save the statements of the boundary's named entities.");
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        AppendLine("internal static void Register()");
        Block(() =>
        {
            foreach (var entity in boundary.Entities)
            {
                AppendLine($"{Ns}.DisplayNameRegistry.Register(typeof(global::{entity.FullTypeName}), new {Ns}.DisplayNameEntity(\"{entity.EntityType}\", {(entity.IsTenantScoped ? "true" : "false")},");
                IncreaseIndent();
                AppendLine($"new global::System.Collections.Generic.Dictionary<string, {Ns}.DisplayNameStatements>");
                AppendLine("{");
                IncreaseIndent();
                foreach (var dialect in DisplayNameStatementsBuilder.For(entity, boundary.TenantScoped, snakeCase))
                    RenderDialect(dialect);
                DecreaseIndent();
                AppendLine("}));");
                DecreaseIndent();
            }
        });
    }

    private void RenderDialect(DisplayNameDialectModel dialect)
    {
        AppendLine($"[\"{dialect.Dialect}\"] = new {Ns}.DisplayNameStatements");
        AppendLine("{");
        IncreaseIndent();
        AppendLine($"Recompute = {Literal(dialect.Recompute)},");
        AppendLine($"Read = {Literal(dialect.Read)},");
        AppendLine($"FirstBatchEnd = {Literal(dialect.FirstBatchEnd)},");
        AppendLine($"FirstBatch = {Literal(dialect.FirstBatch)},");
        AppendLine($"NextBatchEnd = {Literal(dialect.NextBatchEnd)},");
        AppendLine($"NextBatch = {Literal(dialect.NextBatch)},");
        AppendLine($"Triggers = [{string.Join(", ", dialect.Triggers.Select(Literal))}],");
        AppendLine($"DropTriggers = [{string.Join(", ", dialect.DropTriggers.Select(Literal))}],");
        DecreaseIndent();
        AppendLine("},");
    }

    private void RenderTokens()
    {
        XmlSummary("The tokens a pattern of <paramref name=\"entityType\"/> may name, custom fields aside; null for a type the boundary does not name.");
        AppendLine("public static global::System.Collections.Generic.IReadOnlyCollection<string>? TokensOf(string entityType) => entityType switch");
        AppendLine("{");
        IncreaseIndent();
        foreach (var entity in boundary.Entities)
            AppendLine($"\"{entity.EntityType}\" => [{string.Join(", ", entity.Tokens.Select(t => Literal(t.Name)))}],");
        AppendLine("_ => null,");
        DecreaseIndent();
        AppendLine("};");
        AppendLine();
        XmlSummary("Whether a pattern of <paramref name=\"entityType\"/> may name a custom field (<c>@{CustomFields.id}</c>).");
        var fielded = boundary.Entities.Where(e => e.CustomFields is not null).Select(e => $"\"{e.EntityType}\"").ToList();
        AppendLine($"public static bool HasCustomFields(string entityType) => {(fielded.Count == 0 ? "false" : $"entityType is {string.Join(" or ", fielded)}")};");
    }

    private static string Literal(string text) => "\"" + StringHelper.CSharpLiteral(text) + "\"";
}
