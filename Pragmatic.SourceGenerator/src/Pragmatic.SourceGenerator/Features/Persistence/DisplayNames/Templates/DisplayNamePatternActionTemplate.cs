using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary>
///     <c>Set{Boundary}DisplayNamePatternAction</c>: writes the caller's tenant's pattern for an entity type, a category (or every category) and a
///     language, or removes it with an empty pattern, then has the names recomputed: queued as the boundary's job where Pragmatic.Jobs is
///     referenced, run in the request otherwise. The pattern is parsed and its tokens checked against the entity's before anything is written.
/// </summary>
/// <param name="table">The pattern table.</param>
/// <param name="queues">True where the compilation references Pragmatic.Jobs: the recompute is the boundary's job, scheduled.</param>
internal sealed class DisplayNamePatternActionTemplate(DisplayNameTableModel table, bool queues) : CSharpTemplate
{
    private const string ValidationError = "global::Pragmatic.Validation.Types.ValidationError";
    private const string Patterns = "global::Pragmatic.Persistence.DisplayNames.DisplayNamePatterns";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.SetActionTypeName, "Action", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("System.Linq");
        AddUsing("Pragmatic.Actions.Abstractions");
        AddUsing("Pragmatic.Actions.Attributes");
        AddUsing("Pragmatic.Result");
        AddUsing("Pragmatic.Result.Http");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated action: writes the caller's tenant's pattern in <see cref=\"{table.TypeName}\"/>, and recomputes the names it applies to.");
        AppendLine("[DomainAction]");
        if (table.BoundaryFullTypeName is not null)
            AppendLine($"[global::Pragmatic.Persistence.Entity.BelongsTo<global::{table.BoundaryFullTypeName}>]");
        Class(table.SetActionTypeName, RenderBody,
            accessModifier: AccessModifier.Public,
            modifiers: new ClassModifiers { Partial = true, Sealed = true },
            baseType: "VoidDomainAction");
    }

    private void RenderBody()
    {
        AppendLine($"private global::Pragmatic.Persistence.Repository.IRepository<{table.TypeName}> _patterns = null!;");
        AppendLine("private global::Pragmatic.Persistence.Repository.IUnitOfWork _unitOfWork = null!;");
        AppendLine(queues
            ? "private global::Pragmatic.Jobs.IJobScheduler _jobs = null!;"
            : "private global::System.IServiceProvider _services = null!;");
        AppendLine();
        AppendLine("public required string EntityType { get; init; }");
        XmlSummary("The <c>[ClassifiedBy]</c> value the pattern applies to; null or empty for every category.");
        AppendLine("public string? Category { get; init; }");
        AppendLine("public required string Language { get; init; }");
        XmlSummary("The pattern (<c>@Code - @Category.Title</c>); empty removes the tenant's pattern.");
        AppendLine("public required string Pattern { get; init; }");
        AppendLine();
        AppendLine("public override async global::System.Threading.Tasks.Task<VoidResult<IError>> Execute(global::System.Threading.CancellationToken ct = default)");
        Block(RenderExecute);
    }

    private void RenderExecute()
    {
        AppendLine($"var refused = {ValidationError}.Valid;");
        AppendLine($"var tokens = {table.StatementsTypeName}.TokensOf(EntityType);");
        AppendLine("if (tokens is null)");
        Refuse("EntityType", "validation.oneof");
        AppendLine("if (!IsLanguage(Language))");
        Refuse("Language", "validation.regex", "(\"pattern\", \"^[A-Za-z0-9-]{1,35}$\")");
        AppendLine($"if (Category is {{ Length: > {DisplayNamePatternColumns.MaxCategoryLength} }})");
        Refuse("Category", "validation.length", $"(\"min\", 0), (\"max\", {DisplayNamePatternColumns.MaxCategoryLength})");
        AppendLine("string? parts = null;");
        AppendLine("if (!string.IsNullOrEmpty(Pattern) && tokens is not null)");
        Block(() =>
        {
            AppendLine($"if (!{Patterns}.TryParse(Pattern, out var parsed, out var problem))");
            Refuse("Pattern", "validation.pattern", "(\"reason\", problem!)");
            AppendLine("else");
            Block(() =>
            {
                AppendLine($"foreach (var unknown in {Patterns}.UnknownTokens(parsed, [.. tokens]))");
                Block(() =>
                {
                    AppendLine($"if ({table.StatementsTypeName}.HasCustomFields(EntityType) && unknown.StartsWith(\"CustomFields.\", global::System.StringComparison.Ordinal))");
                    IncreaseIndent();
                    AppendLine("continue;");
                    DecreaseIndent();
                    AppendLine("refused = refused.WithFor(nameof(Pattern), \"validation.oneof\", (\"value\", unknown));");
                });
                AppendLine($"parts = {Patterns}.ToJson(parsed);");
            });
        });
        AppendLine("if (refused.IsFailure)");
        IncreaseIndent();
        AppendLine("return VoidResult<IError>.Failure(refused);");
        DecreaseIndent();
        AppendLine();
        AppendLine("var entityType = EntityType;");
        AppendLine("var language = Language;");
        // Lower case, as the statements compare the record's category: a key's text is written in either case by different databases.
        AppendLine("var category = string.IsNullOrEmpty(Category) ? null : Category.ToLowerInvariant();");
        // Through the table's filters: the caller's tenant's own pattern.
        AppendLine("var existing = (await _patterns.FindAsync(global::Pragmatic.Specification.Spec<" + table.TypeName + ">.Where(p => p.EntityType == entityType && p.Category == category && p.Language == language), ct).ConfigureAwait(false))");
        AppendLine("    .FirstOrDefault();");
        AppendLine("if (parts is null)");
        Block(() =>
        {
            AppendLine("if (existing is null)");
            IncreaseIndent();
            AppendLine("return Success;");
            DecreaseIndent();
            AppendLine("_patterns.Remove(existing);");
        });
        AppendLine("else if (existing is null)");
        IncreaseIndent();
        AppendLine($"_patterns.Add(new {table.TypeName} {{ EntityType = entityType, Category = category, Language = language, Parts = parts }});");
        DecreaseIndent();
        AppendLine("else");
        Block(() =>
        {
            AppendLine("existing.Parts = parts;");
            AppendLine("_patterns.Update(existing);");
        });
        AppendLine("await _unitOfWork.SaveChangesAsync(ct).ConfigureAwait(false);");
        AppendLine();
        AppendLine(queues
            ? $"await _jobs.ScheduleAsync<{table.JobTypeName}>(ct: ct).ConfigureAwait(false);"
            : $"await {table.StatementsTypeName}.RecomputeAsync(_services, ct).ConfigureAwait(false);");
        AppendLine("return Success;");
        AppendLine();
        AppendLine("static bool IsLanguage(string? text)");
        Block(() =>
        {
            AppendLine("if (string.IsNullOrEmpty(text) || text!.Length > 35)");
            IncreaseIndent();
            AppendLine("return false;");
            DecreaseIndent();
            AppendLine("foreach (var c in text)");
            IncreaseIndent();
            AppendLine("if (!(char.IsAsciiLetterOrDigit(c) || c == '-'))");
            IncreaseIndent();
            AppendLine("return false;");
            DecreaseIndent();
            DecreaseIndent();
            AppendLine("return true;");
        });
    }

    private void Refuse(string member, string key, string? parameters = null)
    {
        IncreaseIndent();
        AppendLine($"refused = refused.WithFor(nameof({member}), \"{key}\"{(parameters is null ? "" : ", " + parameters)});");
        DecreaseIndent();
    }
}
