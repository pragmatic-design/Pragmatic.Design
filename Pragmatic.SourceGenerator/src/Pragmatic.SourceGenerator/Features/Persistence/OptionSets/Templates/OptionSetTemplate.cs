using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;

/// <summary>
///     Writes <c>{Enum}Options</c> for an enum marked <c>[OptionSet]</c>: switches between a value and its key, the active
///     flag, and the options with their labels. No reflection and no dictionary: the set is known here.
/// </summary>
internal sealed class OptionSetTemplate(OptionSetModel model) : CSharpTemplate
{
    private const string OptionSets = "global::Pragmatic.Persistence.OptionSets";

    protected override string? GeneratorName => "Pragmatic.SourceGenerator/OptionSets";
    protected override string? SourceInfo => $"{model.TypeName} from {model.Namespace}";
    protected override string? TriggerInfo => $"[OptionSet] on {model.TypeName}";

    private string ClassName => model.ClassName;

    public override Artifact RenderOutput()
        => new(VirtualFolderHints.ForType(model.TypeName, "OptionSet", model.Namespace), ToSourceText());

    protected override bool Validate() => model.IsValid;

    public override void RenderFile()
    {
        if (model.Namespace.Length > 0)
        {
            AppendNamespace(model.Namespace);
            AppendLine();
        }

        XmlSummary($"The option set of <see cref=\"{model.FullTypeName}\"/>: what a row stores and the wire carries for each value, and which values a write may choose.");
        AppendLine($"{model.Accessibility} sealed class {ClassName} : {OptionSets}.IOptionSet<{model.FullTypeName}>");
        AppendLine("{");
        IncreaseIndent();
        AppendLine($"private {ClassName}() {{ }}");
        AppendLine();
        RenderToKey();
        AppendLine();
        RenderTryFromKey();
        AppendLine();
        RenderFromKey();
        AppendLine();
        RenderIsActive();
        AppendLine();
        RenderLabel();
        AppendLine();
        RenderDescribe();
        AppendLine();
        RenderJsonConverter();
        DecreaseIndent();
        AppendLine("}");
    }

    /// <summary>
    ///     The wire form is the key, as in the column. Unlike <c>JsonStringEnumConverter</c> a number, the field's name and a key
    ///     in another case are refused: each would let a client depend on what the key exists to make irrelevant.
    /// </summary>
    private void RenderJsonConverter()
    {
        const string Json = "global::System.Text.Json";
        var type = model.FullTypeName;
        var error = Literal($"The JSON value is not a key of {model.TypeName}.");

        XmlSummary($"Writes and reads <see cref=\"{model.FullTypeName}\"/> as its key. Added by the assembly's converter registration.");
        AppendLine($"public sealed class Json : {Json}.Serialization.JsonConverter<{type}>");
        AppendLine("{");
        IncreaseIndent();
        AppendLine($"public override {type} Read(ref {Json}.Utf8JsonReader reader, global::System.Type typeToConvert, {Json}.JsonSerializerOptions options)");
        AppendLine($"    => reader.TokenType == {Json}.JsonTokenType.String ? Parse(reader.GetString()) : throw new {Json}.JsonException({error});");
        AppendLine();
        AppendLine($"public override void Write({Json}.Utf8JsonWriter writer, {type} value, {Json}.JsonSerializerOptions options)");
        AppendLine("    => writer.WriteStringValue(ToKey(value));");
        AppendLine();
        AppendLine($"public override {type} ReadAsPropertyName(ref {Json}.Utf8JsonReader reader, global::System.Type typeToConvert, {Json}.JsonSerializerOptions options)");
        AppendLine("    => Parse(reader.GetString());");
        AppendLine();
        AppendLine($"public override void WriteAsPropertyName({Json}.Utf8JsonWriter writer, {type} value, {Json}.JsonSerializerOptions options)");
        AppendLine("    => writer.WritePropertyName(ToKey(value));");
        AppendLine();
        AppendLine($"private static {type} Parse(string? key)");
        AppendLine($"    => key is not null && TryFromKey(key, out var value) ? value : throw new {Json}.JsonException({error});");
        DecreaseIndent();
        AppendLine("}");
    }

    /// <summary>One arm per distinct constant: a second field with the same value is an alias, and two identical arms do not compile.</summary>
    private IEnumerable<OptionSetMemberModel> DistinctByValue()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return model.Members.Where(m => seen.Add(m.Value));
    }

    private void RenderToKey()
    {
        XmlSummary("The stored key of a value. Throws for a value the enum does not declare: there is no key to write for it.");
        AppendLine($"public static string ToKey({model.FullTypeName} value) => value switch");
        AppendLine("{");
        IncreaseIndent();
        foreach (var member in DistinctByValue())
            AppendLine($"{model.FullTypeName}.{member.Name} => {Literal(member.Key)},");
        AppendLine($"_ => throw new global::System.ArgumentOutOfRangeException(nameof(value), value, {Literal($"{model.TypeName} declares no such value, so it has no key to store.")}),");
        DecreaseIndent();
        AppendLine("};");
    }

    private void RenderTryFromKey()
    {
        XmlSummary("The value a key names, compared ordinally; false for a key the set does not declare.");
        AppendLine($"public static bool TryFromKey(string key, out {model.FullTypeName} value)");
        AppendLine("{");
        IncreaseIndent();
        AppendLine("switch (key)");
        AppendLine("{");
        IncreaseIndent();
        foreach (var member in model.Members)
        {
            AppendLine($"case {Literal(member.Key)}:");
            IncreaseIndent();
            AppendLine($"value = {model.FullTypeName}.{member.Name};");
            AppendLine("return true;");
            DecreaseIndent();
        }

        AppendLine("default:");
        IncreaseIndent();
        AppendLine("value = default;");
        AppendLine("return false;");
        DecreaseIndent();
        DecreaseIndent();
        AppendLine("}");
        DecreaseIndent();
        AppendLine("}");
    }

    /// <summary>
    ///     What a column converter reads with: an expression tree cannot hold <c>TryFromKey</c>'s out parameter, and a stored key
    ///     the set does not declare is a row nothing can read correctly, not an answer to give.
    /// </summary>
    private void RenderFromKey()
    {
        XmlSummary("The value a stored key names. Throws for a key the set does not declare: a column holding one was written by something else.");
        AppendLine($"public static {model.FullTypeName} FromKey(string key)");
        AppendLine($"    => TryFromKey(key, out var value) ? value : throw new global::System.InvalidOperationException(" +
                   $"\"The stored value '\" + key + \"' is not a key of {model.TypeName}.\");");
    }

    private void RenderIsActive()
    {
        XmlSummary("True for a declared value a write may choose.");
        AppendLine($"public static bool IsActive({model.FullTypeName} value) => value switch");
        AppendLine("{");
        IncreaseIndent();
        foreach (var member in DistinctByValue())
            AppendLine($"{model.FullTypeName}.{member.Name} => {(member.Active ? "true" : "false")},");
        AppendLine("_ => false,");
        DecreaseIndent();
        AppendLine("};");
    }

    /// <summary>
    ///     The label of a value from the compilation's translation files, written here because the readers that need it have no provider to
    ///     ask: a projection's last step and a sort in SQL. A value no file translates reads as its key, never as an empty text. A new
    ///     instance per call: <c>LocalizedString</c> can be changed in place, and a shared one would carry a caller's change to the next.
    /// </summary>
    private void RenderLabel()
    {
        const string Localized = "global::Pragmatic.Internationalization.Types.LocalizedString";
        XmlSummary("The label of a value in each language the translation files give it; its key when none does.");
        AppendLine($"public static {Localized} Label({model.FullTypeName} value) => value switch");
        AppendLine("{");
        IncreaseIndent();
        foreach (var member in DistinctByValue())
        {
            List<string> pairs = member.Label.IsEmpty
                ? [$"(\"en\", {Literal(member.Key)})"]
                : member.Label.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => $"({Literal(t.Key)}, {Literal(t.Value)})").ToList();
            AppendLine($"{model.FullTypeName}.{member.Name} => {Localized}.From({string.Join(", ", pairs)}),");
        }

        AppendLine($"_ => {Localized}.From(value.ToString()),");
        DecreaseIndent();
        AppendLine("};");
    }

    private void RenderDescribe()
    {
        XmlSummary("Every option in declaration order, each label in the cultures given from the provider's translations (a culture it has no translation for is left out).");
        AppendLine($"public static global::System.Collections.Generic.IReadOnlyList<{OptionSets}.Option> Describe(global::Pragmatic.Internationalization.Providers.ILocalizationProvider provider, global::System.Collections.Generic.IReadOnlyList<string> cultures)");
        AppendLine("{");
        IncreaseIndent();
        AppendLine("global::System.ArgumentNullException.ThrowIfNull(provider);");
        AppendLine("global::System.ArgumentNullException.ThrowIfNull(cultures);");
        AppendLine("return");
        AppendLine("[");
        IncreaseIndent();
        foreach (var member in DistinctByValue())
            AppendLine($"new {OptionSets}.Option({Literal(member.Key)}, Label(provider, cultures, {Literal(member.LabelKey)}), {(member.Active ? "true" : "false")}),");
        DecreaseIndent();
        AppendLine("];");
        DecreaseIndent();
        AppendLine("}");
        AppendLine();
        AppendLine("private static global::Pragmatic.Internationalization.Types.LocalizedString Label(global::Pragmatic.Internationalization.Providers.ILocalizationProvider provider, global::System.Collections.Generic.IReadOnlyList<string> cultures, string key)");
        AppendLine("{");
        IncreaseIndent();
        AppendLine("var label = new global::Pragmatic.Internationalization.Types.LocalizedString();");
        AppendLine("foreach (var culture in cultures)");
        AppendLine("{");
        IncreaseIndent();
        AppendLine("if (provider.GetString(key, culture) is { } text)");
        IncreaseIndent();
        AppendLine("label.Set(culture, text);");
        DecreaseIndent();
        DecreaseIndent();
        AppendLine("}");
        AppendLine();
        AppendLine("return label;");
        DecreaseIndent();
        AppendLine("}");
    }

    private static string Literal(string value) => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, quote: true);
}
