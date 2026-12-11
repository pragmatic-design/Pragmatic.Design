using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary><c>List{Boundary}OptionsQuery</c>: the options of one set, in their order, paged.</summary>
/// <param name="table">The option table.</param>
/// <param name="declaresItsSort">
///     True where an engine persists the table: the engine reads a query off its declarations, so the sort says so with <c>[Sort]</c>; with
///     EF Core the query's model is handed to QueryFeature and the class carries none.
/// </param>
internal sealed class TenantOptionListQueryTemplate(TenantOptionTableModel table, bool declaresItsSort) : CSharpTemplate
{
    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? TriggerInfo => table.Trigger;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(table.ListQueryTypeName, "QueryClass", table.Namespace), ToSourceText());

    public override void RenderFile()
    {
        AddUsing("Pragmatic.Persistence.Query.Attributes");
        AddUsing("Pragmatic.Persistence.Query");
        AppendNamespace(table.Namespace);
        AppendLine();

        XmlSummary($"SG-generated: lists the options of a set of <see cref=\"{table.TypeName}\"/>, in their order.");
        AppendLine($"[Query<{table.TypeName}, {table.DtoTypeName}>]");
        Class(table.ListQueryTypeName, () =>
        {
            AppendLine("public required string Set { get; init; }");
            AppendLine("public int Page { get; init; } = 1;");
            AppendLine("private int _pageSize = 100;");
            AppendLine("public int PageSize { get => _pageSize; init => _pageSize = value is < 1 or > 200 ? 100 : value; }");
            if (declaresItsSort)
                AppendLine("[Sort(MapTo = \"Order\", DefaultDirection = SortDirection.Ascending)]");
            AppendLine("public SortDirection? OrderSort { get; init; }");
        },
        accessModifier: AccessModifier.Public,
        modifiers: new ClassModifiers { Partial = true });
    }
}
