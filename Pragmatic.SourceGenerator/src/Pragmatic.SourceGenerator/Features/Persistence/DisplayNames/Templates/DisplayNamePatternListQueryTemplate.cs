using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;

/// <summary><c>List{Boundary}DisplayNamePatternsQuery</c>: the caller's tenant's patterns of one entity type, by language, paged.</summary>
/// <param name="table">The pattern table.</param>
/// <param name="declaresItsSort">True where an engine persists the table, which reads a query's sort off its declaration.</param>
internal sealed class DisplayNamePatternListQueryTemplate(DisplayNameTableModel table, bool declaresItsSort) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/DisplayNames";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.ListQueryTypeName, "QueryClass", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("Pragmatic.Persistence.Query.Attributes");
        AddUsing("Pragmatic.Persistence.Query");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated: lists the patterns of an entity type in <see cref=\"{table.TypeName}\"/>, by language.");
        AppendLine($"[Query<{table.TypeName}, {table.DtoTypeName}>]");
        Class(table.ListQueryTypeName, () =>
        {
            AppendLine("public required string EntityType { get; init; }");
            AppendLine("public int Page { get; init; } = 1;");
            AppendLine("private int _pageSize = 100;");
            AppendLine("public int PageSize { get => _pageSize; init => _pageSize = value is < 1 or > 200 ? 100 : value; }");
            if (declaresItsSort)
                AppendLine("[Sort(MapTo = \"Language\", DefaultDirection = SortDirection.Ascending)]");
            AppendLine("public SortDirection? LanguageSort { get; init; }");
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { Partial = true });
    }
}
