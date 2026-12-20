using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Templates;

/// <summary>
///     Emits <c>_Infra.ReportQueries.Sources.g.cs</c>: the catalog of every entity of the assembly with a <c>[Reportable]</c> member, declared to
///     <c>ReportSources</c> when the assembly loads. Each member's reads are lambdas typed to its kind (the key part, a date's buckets, the
///     aggregates, the filter), so a report query is composed from what the compiler wrote and nothing is resolved by name.
/// </summary>
internal sealed class ReportSourcesTemplate(string generatedNamespace, EquatableArray<ReportSourceModel> sources, EquatableArray<string> runOnDocuments)
    : CSharpTemplate
{
    private const string Ns = "global::Pragmatic.Persistence.ReportQueries";
    private const string Documents = "global::Pragmatic.Persistence.ReportQueries.Engines.Documents";
    private const string Enumerable = "global::System.Linq.Enumerable";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/ReportQueries";
    protected override string? TriggerInfo => $"{sources.Length} entity(ies) with [Reportable] members";

    protected override bool Validate() => sources.Any(static s => s.Fields.Length > 0);

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForAssembly("ReportQueries", "Sources"), ToSourceText());

    public override void RenderFile()
    {
        AppendNamespace(generatedNamespace);
        AppendLine();

        XmlSummary("Declares the entities of this assembly that report queries may read, and their reportable members.");
        Class("PragmaticReportSources", RenderBody,
            accessModifier: AccessModifier.Internal,
            modifiers: new ClassModifiers { IsStatic = true });
    }

    private void RenderBody()
    {
        AppendLine("[global::System.Runtime.CompilerServices.ModuleInitializer]");
        AppendLine("internal static void Register()");
        Block(() =>
        {
            foreach (var source in sources.Where(static s => s.Fields.Length > 0))
            {
                AppendLine($"{Ns}.ReportSources.Declare(new {Ns}.ReportSource<{source.EntityFullName}>(\"{StringHelper.CSharpLiteral(source.EntityName)}\",");
                IncreaseIndent();
                AppendLine("[");
                IncreaseIndent();
                foreach (var field in source.Fields)
                    RenderField(source.EntityFullName, field);
                DecreaseIndent();
                AppendLine("]));");
                DecreaseIndent();
            }

            // The documents engine runs an IDocumentEntity, which a runner cannot name from IEntity: the typed run, set once per entity.
            foreach (var entity in runOnDocuments)
                AppendLine($"{Documents}.DocReportExecutors<{entity}>.Run = {Documents}.DocReportExecution.RunAsync<{entity}>;");
        });
    }

    private void RenderField(string entity, ReportFieldModel field)
    {
        var shape = Shape.Of(field);
        var permission = field.ReadPermission is null ? "null" : $"\"{StringHelper.CSharpLiteral(field.ReadPermission)}\"";
        AppendLine($"new {Ns}.ReportField<{entity}>(\"{StringHelper.CSharpLiteral(field.Name)}\", {Ns}.ReportFieldKind.{field.Kind},");
        IncreaseIndent();
        AppendLine($"static (op, value) => {Ns}.ReportFilters.Compare<{entity}, {shape.Type}>(op, value, static row => {shape.Read}, {shape.Parse}, ordered: {(shape.Ordered ? "true" : "false")}),");
        AppendLine($"{permission})");
        DecreaseIndent();
        AppendLine("{");
        IncreaseIndent();

        if (field.Kind == "Date")
        {
            var value = field.IsNullableValue ? $"{field.Read}.Value" : field.Read;
            AppendLine($"Year = static row => (long?){value}.Year,");
            AppendLine($"Month = static row => (long?)({value}.Year * 100 + {value}.Month),");
            AppendLine($"Day = static row => (long?)({value}.Year * 10000 + {value}.Month * 100 + {value}.Day),");
        }
        else
        {
            AppendLine($"Key = (global::System.Linq.Expressions.Expression<global::System.Func<{entity}, {shape.Type}>>)(static row => {shape.Read}),");
        }

        // The member's path on the document: the read without the row and the null-forgiving operator.
        AppendLine($"Path = \"{StringHelper.CSharpLiteral(field.Read.Substring("row.".Length).Replace("!", ""))}\",");

        if (field.Kind == "Enum")
            AppendLine($"EnumName = static value => global::System.Enum.GetName(({field.ValueType})value) ?? value.ToString(global::System.Globalization.CultureInfo.InvariantCulture),");

        if (field.Kind is "Integer" or "Decimal")
        {
            AppendLine($"Sum = static rows => (object?){Enumerable}.Sum(rows, static row => {shape.Read}),");
            AppendLine($"Average = static rows => (object?){Enumerable}.Average(rows, static row => (decimal?){field.Read}),");
        }

        if (field.Kind is "Integer" or "Decimal" or "Date")
        {
            AppendLine($"Min = static rows => (object?){Enumerable}.Min(rows, static row => {shape.Read}),");
            AppendLine($"Max = static rows => (object?){Enumerable}.Max(rows, static row => {shape.Read}),");
        }

        DecreaseIndent();
        AppendLine("},");
    }

    /// <summary>A member's read typed to what its kind holds, the parser of a filter's value, and whether it has an order.</summary>
    private readonly record struct Shape(string Type, string Read, string Parse, bool Ordered)
    {
        public static Shape Of(ReportFieldModel field) => field.Kind switch
        {
            "Text" => new("string?", field.Read, $"{Ns}.ReportValues.Text", false),
            "Integer" => new("long?", $"(long?){field.Read}", $"{Ns}.ReportValues.Integer", true),
            "Decimal" => new("decimal?", $"(decimal?){field.Read}", $"{Ns}.ReportValues.Decimal", true),
            "Boolean" => new("bool?", $"(bool?){field.Read}", $"{Ns}.ReportValues.Boolean", false),
            "Identifier" => new("global::System.Guid?", $"(global::System.Guid?){field.Read}", $"{Ns}.ReportValues.Identifier", false),
            "Enum" => new("long?", $"(long?){field.Read}", $"{Ns}.ReportValues.Enum<{field.ValueType}>", false),
            _ => new($"{field.ValueType}?", $"({field.ValueType}?){field.Read}", $"{Ns}.ReportValues.{DateParser(field.ValueType)}", true),
        };

        private static string DateParser(string type) => type switch
        {
            "global::System.DateTimeOffset" => "DateTimeOffset",
            "global::System.DateOnly" => "DateOnly",
            _ => "DateTime",
        };
    }
}
