using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.Sql.Templates;

/// <summary>
///     A grid on a <c>[HasCustomFields]</c> entity on an engine (#1135, #1149): the entry points take the caller's readable fields, threaded to the
///     clause and the sort. A field named <c>customFields.&lt;id&gt;</c> is a clause the runtime's <c>CustomFieldGrid</c> builds, and a sort on a
///     key of the values column compiled for each kind of read, the field's id its parameter. The overloads without fields pass none, so a custom
///     field is refused as unknown there.
/// </summary>
internal sealed partial class GridAdapterTemplate
{
    private const string Columns = "global::Pragmatic.Persistence.CustomFields.CustomFieldColumns";

    private const string Kinds = "global::Pragmatic.Persistence.Expressions.JsonKeyKind";

    private static readonly string[] s_reads = ["Text", "Number", "Boolean"];

    private bool HasCustomFields => model.Ordering.CustomFieldsColumn is not null;

    private string FieldsParameter => HasCustomFields ? $", {Columns} customFields" : "";

    private string FieldsArgument => HasCustomFields ? ", customFields" : "";

    /// <summary>The entry points with no custom field, forwarding to the ones that take them.</summary>
    private void RenderEntryPointsWithoutFields()
    {
        if (!HasCustomFields)
            return;
        var load = model.Load;
        AppendLine($"    /// <summary>The DevExpress filter as a specification of {model.EntityName}, with no custom field: a field named customFields.&lt;id&gt; is refused.</summary>");
        AppendLine($"    public static {Specification} ToSpecification(global::System.Collections.Generic.IReadOnlyList<object?>? filter) => ToSpecification(filter, {Columns}.None);");
        AppendLine();
        AppendLine("    /// <summary>The page a DevExpress grid asked for, with no custom field: a field named customFields.&lt;id&gt; is refused.</summary>");
        AppendLine($"    public static global::System.Threading.Tasks.Task<{load.Page}> LoadAsync({load.Session} session, {Adapters}.DevExpressLoadOptions options, global::System.Threading.CancellationToken ct = default)");
        AppendLine($"        => LoadAsync(session, options, {Columns}.None, ct);");
        AppendLine();
        if (!model.HasRepository)
            return;
        AppendLine("    /// <summary>The page a DevExpress grid asked for through the repository, with no custom field: a field named customFields.&lt;id&gt; is refused.</summary>");
        AppendLine($"    public static global::System.Threading.Tasks.Task<global::Pragmatic.Persistence.Query.Results.PagedResult<{model.EntityType}>> LoadAsync({Repository}<{model.EntityType}> repository, {Adapters}.DevExpressLoadOptions options, global::System.Threading.CancellationToken ct = default)");
        AppendLine($"        => LoadAsync(repository, options, {Columns}.None, ct);");
        AppendLine();
    }

    /// <summary>
    ///     The clause on a custom field, as lambdas the engine compiles where they are written: the field's id and the value captured, so both
    ///     are parameters. A null is tested through the field's own read, which is null exactly where the key is missing.
    /// </summary>
    private void RenderCustomFieldClause()
    {
        if (!HasCustomFields)
            return;
        var member = Core.TraitPropertyResolver.CustomFieldsMember;
        string Read(string kind) => $"global::Pragmatic.Persistence.Expressions.JsonKeyReads.{kind}(e.{member}, id, path)";
        void Arm(string tokens, string condition) => AppendLine($"            {tokens} => {Spec}.Where(e => {condition}),");
        const string equal = "\"=\" or \"==\" or \"equals\"";
        const string notEqual = "\"<>\" or \"!=\" or \"notequals\"";

        AppendLine($"    private static {Specification} CustomFieldClause(string field, string? op, object? value, {Columns} customFields)");
        AppendLine("    {");
        AppendLine($"        if (customFields.Find(field) is not {{ }} custom || {Columns}.ReadOf(custom.Kind) is not {{ }} read)");
        AppendLine("            throw RejectedField(field);");
        AppendLine("        if (op is null)");
        AppendLine("            throw Unsupported(field, op);");
        AppendLine("        var id = custom.FieldId;");
        AppendLine("        var path = global::Pragmatic.Persistence.Expressions.JsonKeyReads.PathOf(id);");
        AppendLine("        var normalized = op.ToLowerInvariant();");
        AppendLine("        if (Unwrap(value) is null)");
        AppendLine("        {");
        AppendLine($"            var missing = normalized is {equal} ? true : normalized is {notEqual} ? false : throw Unusable(field);");
        AppendLine("            return read switch");
        AppendLine("            {");
        foreach (var kind in new[] { "Number", "Boolean", "Text" })
        {
            var arm = kind == "Text" ? "_" : $"{Kinds}.{kind}";
            AppendLine($"                {arm} => missing ? {Spec}.Where(e => {Read(kind)} == null) : {Spec}.Where(e => {Read(kind)} != null),");
        }

        AppendLine("            };");
        AppendLine("        }");
        AppendLine();
        AppendLine($"        if (read == {Kinds}.Number)");
        AppendLine("        {");
        AppendLine("            if (!TryConvert<double>(value, out var number))");
        AppendLine("                throw Unusable(field);");
        AppendLine("            return normalized switch");
        AppendLine("            {");
        Arm(equal, $"{Read("Number")} == number");
        Arm(notEqual, $"{Read("Number")} != number");
        Arm("\">\" or \"gt\"", $"{Read("Number")} > number");
        Arm("\">=\" or \"gte\"", $"{Read("Number")} >= number");
        Arm("\"<\" or \"lt\"", $"{Read("Number")} < number");
        Arm("\"<=\" or \"lte\"", $"{Read("Number")} <= number");
        AppendLine("                _ => throw Unsupported(field, op),");
        AppendLine("            };");
        AppendLine("        }");
        AppendLine();
        AppendLine($"        if (read == {Kinds}.Boolean)");
        AppendLine("        {");
        AppendLine("            if (!TryConvert<bool>(value, out var flag))");
        AppendLine("                throw Unusable(field);");
        AppendLine("            return normalized switch");
        AppendLine("            {");
        Arm(equal, $"{Read("Boolean")} == flag");
        Arm(notEqual, $"{Read("Boolean")} != flag");
        AppendLine("                _ => throw Unsupported(field, op),");
        AppendLine("            };");
        AppendLine("        }");
        AppendLine();
        AppendLine("        // A text, a choice's key, a link; a date compares in order too, its yyyy-MM-dd ordering as its text does.");
        AppendLine("        if (Unwrap(value) is not string text)");
        AppendLine("            throw Unusable(field);");
        AppendLine($"        var ordered = custom.Kind == global::Pragmatic.Persistence.CustomFields.CustomFieldKind.Date;");
        AppendLine("        return normalized switch");
        AppendLine("        {");
        Arm(equal, $"{Read("Text")} == text");
        Arm(notEqual, $"{Read("Text")} != text");
        Arm("\"contains\"", $"{Read("Text")} != null && {Read("Text")}!.Contains(text)");
        Arm("\"notcontains\"", $"{Read("Text")} == null || !{Read("Text")}!.Contains(text)");
        Arm("\"startswith\"", $"{Read("Text")} != null && {Read("Text")}!.StartsWith(text)");
        Arm("\"endswith\"", $"{Read("Text")} != null && {Read("Text")}!.EndsWith(text)");
        Arm("\">\" or \"gt\" when ordered", $"string.Compare({Read("Text")}, text) > 0");
        Arm("\">=\" or \"gte\" when ordered", $"string.Compare({Read("Text")}, text) >= 0");
        Arm("\"<\" or \"lt\" when ordered", $"string.Compare({Read("Text")}, text) < 0");
        Arm("\"<=\" or \"lte\" when ordered", $"string.Compare({Read("Text")}, text) <= 0");
        AppendLine("            _ => throw Unsupported(field, op),");
        AppendLine("        };");
        AppendLine("    }");
        AppendLine();
    }

    /// <summary>In <c>Ordering</c>'s loop: a custom field the caller may read orders by the compiled key of its read, its id the key's value.</summary>
    private void RenderCustomFieldOrderKey()
    {
        AppendLine($"            if ({Columns}.Names(descriptor.Selector ?? \"\"))");
        AppendLine("            {");
        AppendLine($"                if (customFields.Find(descriptor.Selector!) is {{ }} custom && {Columns}.ReadOf(custom.Kind) is {{ }} read)");
        AppendLine("                {");
        AppendLine("                    ordering = ordering.Then(read switch");
        AppendLine("                    {");
        AppendLine($"                        {Kinds}.Number => __OrderBy_CustomFieldNumber,");
        AppendLine($"                        {Kinds}.Boolean => __OrderBy_CustomFieldBoolean,");
        AppendLine("                        _ => __OrderBy_CustomFieldText,");
        AppendLine("                    }, descriptor.Desc, new object?[] { custom.FieldId });");
        AppendLine("                }");
        AppendLine();
        AppendLine("                continue;");
        AppendLine("            }");
        AppendLine();
    }

    /// <summary>The runtime builder of the custom fields' clauses and sorts, and the values column's key for each read.</summary>
    private void RenderCustomFieldStatics()
    {
        if (model.Ordering.CustomFieldsColumn is not { } column)
            return;
        var member = Core.TraitPropertyResolver.CustomFieldsMember;
        AppendLine($"    private static readonly {Adapters}.CustomFieldGrid<{model.EntityType}> s_customFields = new(\"{member}\", e => e.{member});");
        var factory = model.Ordering.JsonKeyFactory ?? model.Ordering.Key + ".OnJsonKey";
        foreach (var read in s_reads)
            AppendLine($"    private static readonly {model.Ordering.Key} __OrderBy_CustomField{read} = {factory}({SqlInterceptorGenerator.Literal(column)}, {Kinds}.{read});");
    }
}
